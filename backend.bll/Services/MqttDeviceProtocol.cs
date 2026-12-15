/**
 * Real protocol driver: MQTT (APP-07).
 *
 * Plugged into the protocol layer of APP-04 and registered before
 * the simulated driver, so devices whose catalog protocol is MQTT use
 * a real broker while the others stay simulated. Nothing changes for
 * the API or the UI.
 *
 * Topic convention (see Documentation/MQTT.md):
 *   {prefix}/devices/{deviceId}/availability  "online" | "offline"
 *   {prefix}/devices/{deviceId}/state         {"power":"on","consumption":42}
 *   {prefix}/devices/{deviceId}/set           commands sent by Alfred (CTL)
 * Devices (or a bridge) should publish both as retained messages and
 * set "offline" as their MQTT last will.
 *
 * The driver stays connected in the background (reconnects when the
 * broker is down) and keeps the last state of each device in memory.
 * A device that never published is reported offline.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using MQTTnet;

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace Backend.BLL.Services;

//
//  Class
//

public class MqttDeviceProtocol(
    IOptions<MqttConfig> mqttConfig,
    ILogger<MqttDeviceProtocol> logger,
    TimeProvider? timeProvider = null,
    // SUP-04: broker lost / back in the supervision logs (optional in tests).
    IServiceScopeFactory? scopeFactory = null
) : BackgroundService, IDeviceProtocol
{
    // Last known broker state, so only changes are logged (not every retry).
    private bool? brokerReachable;

    //
    //  Properties
    //

    private readonly MqttConfig config = mqttConfig.Value;
    private readonly ConcurrentDictionary<Guid, DeviceSnapshot> snapshots = new();

    // Units of the well-known value keys; other keys have none.
    private static readonly Dictionary<string, string> Units = new()
    {
        ["brightness"] = "%",
        ["position"] = "%",
        ["humidity"] = "%",
        ["temperature"] = "°C",
        ["target"] = "°C",
        ["consumption"] = "W",
        // EVO-03
        ["freezer"] = "°C",
        ["remaining"] = "min",
        ["progress"] = "%",
    };

    private IMqttClient? client;

    //
    //  Methods — IDeviceProtocol
    //

    public bool Supports(DeviceProtocol protocol) =>
        this.config.Enabled && protocol == DeviceProtocol.Mqtt;

    // Nothing to pair: the device is known by its id in the topics.
    public Task<DeviceState> ConnectAsync(
        Device device,
        CompatibleDevice model,
        CancellationToken cancellationToken = default)
    {
        return this.GetStateAsync(device, model, cancellationToken);
    }

    public Task<DeviceState> GetStateAsync(
        Device device,
        CompatibleDevice model,
        CancellationToken cancellationToken = default)
    {
        if (!this.snapshots.TryGetValue(device.Id, out DeviceSnapshot? snapshot))
        {
            return Task.FromResult(new DeviceState(DeviceStatus.Offline, []));
        }

        // No availability message yet: a received state means online.
        bool online = snapshot.Available ?? snapshot.Readings.Count > 0;

        return Task.FromResult(new DeviceState(
            online ? DeviceStatus.Online : DeviceStatus.Offline,
            snapshot.Readings));
    }

    /**
     * CTL-01 to CTL-03: publish the command on .../set. The cached
     * state is updated right away so the UI shows the change; the
     * device's next .../state message is the source of truth.
     */
    public async Task<DeviceState> SendCommandAsync(
        Device device,
        CompatibleDevice model,
        DeviceCommand command,
        CancellationToken cancellationToken = default)
    {
        if (this.client is not { IsConnected: true })
        {
            throw new ConflictException(
                "Le serveur MQTT est injoignable : la commande n'a pas pu être envoyée.");
        }

        var payload = new Dictionary<string, object>();
        if (command.Power is bool power)
        {
            payload["power"] = power;
        }
        if (command.Brightness is int brightness)
        {
            payload["brightness"] = brightness;
        }
        if (command.Color is string color)
        {
            payload["color"] = color.ToUpperInvariant();
        }
        if (command.Position is int position)
        {
            payload["position"] = position;
        }
        // EVO-03
        if (command.Cycle is ApplianceCycleAction cycle)
        {
            payload["cycle"] = cycle.ToString().ToLowerInvariant();
        }
        if (command.Program is string program)
        {
            payload["program"] = program;
        }
        if (command.Target is double target)
        {
            payload["target"] = target;
        }

        string json = JsonSerializer.Serialize(payload);
        await this.client.PublishAsync(
            new MqttApplicationMessageBuilder()
                .WithTopic($"{this.config.TopicPrefix}/devices/{device.Id}/set")
                .WithPayload(json)
                .Build(),
            cancellationToken);

        // A cycle order ("start") is not a state ("running"): the
        // appliance reports its cycle itself on .../state (EVO-03).
        IReadOnlyList<DeviceReading> sent = (ParseState(json) ?? [])
            .Where(reading => reading.Key is not ("cycle" or "program"))
            .ToList();
        this.snapshots.AddOrUpdate(
            device.Id,
            _ => new DeviceSnapshot(null, sent),
            (_, current) => current with { Readings = Merge(current.Readings, sent) });

        return await this.GetStateAsync(device, model, cancellationToken);
    }

    public Task DisconnectAsync(
        Device device,
        CancellationToken cancellationToken = default)
    {
        this.snapshots.TryRemove(device.Id, out _);
        return Task.CompletedTask;
    }

    //
    //  Methods — incoming messages
    //

    /**
     * Applies one MQTT message to the cache. Public so it can be unit
     * tested without a broker. Unknown topics and invalid payloads are
     * ignored (a device must not be able to break the backend).
     */
    public void HandleMessage(string topic, string payload)
    {
        string prefix = $"{this.config.TopicPrefix}/devices/";
        if (!topic.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }

        string[] parts = topic[prefix.Length..].Split('/');
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out Guid deviceId))
        {
            return;
        }

        switch (parts[1])
        {
            case "availability":
                bool? available = payload.Trim().ToLowerInvariant() switch
                {
                    "online" => true,
                    "offline" => false,
                    _ => null
                };
                if (available is not null)
                {
                    this.snapshots.AddOrUpdate(
                        deviceId,
                        _ => new DeviceSnapshot(available, []),
                        (_, current) => current with { Available = available });
                }
                break;

            case "state":
                IReadOnlyList<DeviceReading>? readings = ParseState(payload);
                if (readings is not null)
                {
                    var receivedAt = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
                    readings = readings.Select(reading => reading with { MeasuredAt = reading.MeasuredAt ?? receivedAt }).ToArray();
                    this.snapshots.AddOrUpdate(
                        deviceId,
                        _ => new DeviceSnapshot(null, readings),
                        (_, current) => current with { Readings = readings });
                }
                break;
        }
    }

    //
    //  Methods — connection (BackgroundService)
    //

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!this.config.Enabled)
        {
            return;
        }

        var factory = new MqttClientFactory();
        this.client = factory.CreateMqttClient();
        this.client.ApplicationMessageReceivedAsync += args =>
        {
            this.HandleMessage(
                args.ApplicationMessage.Topic,
                args.ApplicationMessage.ConvertPayloadToString() ?? string.Empty);
            return Task.CompletedTask;
        };

        MqttClientOptionsBuilder options = new MqttClientOptionsBuilder()
            .WithTcpServer(this.config.Host, this.config.Port)
            .WithClientId(this.config.ClientId)
            .WithCleanStart(true);
        if (!string.IsNullOrEmpty(this.config.Username))
        {
            options = options.WithCredentials(this.config.Username, this.config.Password);
        }

        MqttClientOptions clientOptions = options.Build();
        string filter = $"{this.config.TopicPrefix}/devices/+/+";
        TimeSpan delay = TimeSpan.FromSeconds(this.config.ReconnectDelaySeconds);

        // Keep the connection alive; retained messages refill the cache
        // after each (re)subscription.
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!this.client.IsConnected)
            {
                try
                {
                    await this.client.ConnectAsync(clientOptions, stoppingToken);
                    await this.client.SubscribeAsync(
                        factory.CreateSubscribeOptionsBuilder()
                            .WithTopicFilter(filter)
                            .Build(),
                        stoppingToken);
                    logger.LogInformation(
                        "MQTT connected to {Host}:{Port}, listening on {Filter}",
                        this.config.Host,
                        this.config.Port,
                        filter);
                    await this.ReportBrokerStateAsync(true, null, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(
                        "MQTT broker {Host}:{Port} unreachable ({Message}), retrying in {Delay}s",
                        this.config.Host,
                        this.config.Port,
                        ex.Message,
                        delay.TotalSeconds);
                    await this.ReportBrokerStateAsync(false, ex.Message, stoppingToken);
                }
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        if (this.client is { IsConnected: true })
        {
            await this.client.DisconnectAsync(cancellationToken: cancellationToken);
        }
        this.client?.Dispose();
    }

    //
    //  Helpers
    //

    // SUP-04: one log when the broker is lost, one when it is back.
    private async Task ReportBrokerStateAsync(bool reachable, string? error, CancellationToken cancellationToken)
    {
        if (this.brokerReachable == reachable || scopeFactory is null)
        {
            this.brokerReachable = reachable;
            return;
        }

        bool firstSuccess = this.brokerReachable is null && reachable;
        this.brokerReachable = reachable;
        if (firstSuccess)
        {
            return;
        }

        using IServiceScope scope = scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISupervisionLogger>().LogAsync(
            SupervisionLogType.System,
            reachable ? SupervisionLogLevel.Info : SupervisionLogLevel.Warning,
            reachable
                ? $"Serveur MQTT {this.config.Host}:{this.config.Port} de nouveau joignable."
                : $"Serveur MQTT {this.config.Host}:{this.config.Port} injoignable : {error}",
            cancellationToken: cancellationToken);
    }


    // JSON object of values -> readings; null when the payload is invalid.
    private static IReadOnlyList<DeviceReading>? ParseState(string payload)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var readings = new List<DeviceReading>();
            DateTime? measuredAt = document.RootElement.TryGetProperty("measuredAt", out var timestamp)
                && timestamp.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(timestamp.GetString(), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var parsed)
                ? parsed.UtcDateTime : null;
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Name.Equals("measuredAt", StringComparison.OrdinalIgnoreCase))
                    continue;
                string? value = property.Value.ValueKind switch
                {
                    JsonValueKind.True => "on",
                    JsonValueKind.False => "off",
                    JsonValueKind.Number => property.Value.GetDouble().ToString(CultureInfo.InvariantCulture),
                    JsonValueKind.String => property.Value.GetString(),
                    _ => null
                };

                if (value is not null)
                {
                    string key = property.Name.ToLowerInvariant();
                    readings.Add(new DeviceReading(key, value, Units.GetValueOrDefault(key), measuredAt));
                }
            }

            return readings;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Sent values replace the cached ones with the same key.
    private static IReadOnlyList<DeviceReading> Merge(
        IReadOnlyList<DeviceReading> current,
        IReadOnlyList<DeviceReading> sent)
    {
        var keys = sent.Select(reading => reading.Key).ToHashSet();
        return [.. current.Where(reading => !keys.Contains(reading.Key)), .. sent];
    }

    // Available is null until the device sends an availability message.
    private sealed record DeviceSnapshot(bool? Available, IReadOnlyList<DeviceReading> Readings);
}

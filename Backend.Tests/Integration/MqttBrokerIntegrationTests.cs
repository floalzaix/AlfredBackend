/**
 * Integration test of the MQTT driver (APP-07) against a real broker.
 *
 * An MQTTnet broker runs in-process on a free local port; a test
 * client plays the physical device and publishes retained messages.
 */

//
//  Imports
//

namespace Backend.Tests.Integration;

using Backend.BLL;
using Backend.BLL.Services;
using Backend.Models;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using MQTTnet;
using MQTTnet.Server;

using System.Net;
using System.Net.Sockets;

//
//  Class
//

public class MqttBrokerIntegrationTests : IAsyncLifetime
{
    //
    //  Properties
    //

    private readonly int port = FreePort();
    private MqttServer? broker;
    private MqttDeviceProtocol? protocol;
    private IMqttClient? fakeDevice;

    private readonly Device device = new() { Id = Guid.NewGuid(), Name = "Prise salon" };

    private readonly CompatibleDevice plug = new()
    {
        Id = Guid.NewGuid(),
        Name = "Prise connectée",
        Type = DeviceType.Plug,
        Protocol = DeviceProtocol.Mqtt
    };

    //
    //  Lifecycle
    //

    public async Task InitializeAsync()
    {
        this.broker = new MqttServerFactory().CreateMqttServer(
            new MqttServerOptionsBuilder()
                .WithDefaultEndpoint()
                .WithDefaultEndpointPort(this.port)
                .Build());
        await this.broker.StartAsync();

        this.fakeDevice = new MqttClientFactory().CreateMqttClient();
        await this.fakeDevice.ConnectAsync(
            new MqttClientOptionsBuilder()
                .WithTcpServer("127.0.0.1", this.port)
                .WithClientId("fake-device")
                .Build());
    }

    public async Task DisposeAsync()
    {
        if (this.protocol is not null)
        {
            await this.protocol.StopAsync(CancellationToken.None);
        }
        this.fakeDevice?.Dispose();
        if (this.broker is not null)
        {
            await this.broker.StopAsync();
            this.broker.Dispose();
        }
    }

    //
    //  Methods
    //

    [Fact]
    public async Task RetainedStatePublishedBeforeStart_ShouldBeReadOnConnect()
    {
        // The device published before the backend started (retained).
        await this.PublishAsync("state", """{"power": "on", "consumption": 61}""");

        await this.StartProtocolAsync();

        DeviceState state = await this.WaitForStateAsync(s => s.Status == DeviceStatus.Online);
        Assert.Contains(state.Readings, r => r.Key == "consumption" && r.Value == "61" && r.Unit == "W" && r.MeasuredAt is not null);
    }

    [Fact]
    public async Task LiveMessages_ShouldUpdateStatusAndValues()
    {
        await this.StartProtocolAsync();

        await this.PublishAsync("availability", "online");
        await this.PublishAsync("state", """{"power": false, "consumption": 0}""");
        DeviceState online = await this.WaitForStateAsync(
            s => s.Status == DeviceStatus.Online && s.Readings.Count == 2);
        Assert.Contains(online.Readings, r => r.Key == "power" && r.Value == "off" && r.MeasuredAt is not null);

        // e.g. the device's last will when it drops.
        await this.PublishAsync("availability", "offline");
        await this.WaitForStateAsync(s => s.Status == DeviceStatus.Offline);
    }

    [Fact]
    public async Task SendCommand_ShouldPublishOnSetTopicAndShowNewValue()
    {
        var received = new TaskCompletionSource<string>();
        this.fakeDevice!.ApplicationMessageReceivedAsync += args =>
        {
            received.TrySetResult(args.ApplicationMessage.ConvertPayloadToString());
            return Task.CompletedTask;
        };
        await this.fakeDevice.SubscribeAsync(
            new MqttClientFactory().CreateSubscribeOptionsBuilder()
                .WithTopicFilter($"alfred/devices/{this.device.Id}/set")
                .Build());

        await this.StartProtocolAsync();
        await this.PublishAsync("state", """{"power": "on", "consumption": 61}""");
        await this.WaitForStateAsync(s => s.Status == DeviceStatus.Online);

        DeviceState state = await this.protocol!.SendCommandAsync(
            this.device, this.plug, new DeviceCommand(Power: false));

        // The device receives the command…
        string payload = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("""{"power":false}""", payload);
        // …and the UI shows the change at once, other values kept.
        Assert.Contains(state.Readings, r => r.Key == "power" && r.Value == "off");
        Assert.Contains(state.Readings,
            r => r.Key == "consumption" && r.Value == "61" && r.Unit == "W" && r.MeasuredAt is not null);
    }

    //
    //  Helpers
    //

    private async Task StartProtocolAsync()
    {
        this.protocol = new MqttDeviceProtocol(
            Options.Create(new MqttConfig
            {
                Enabled = true,
                Host = "127.0.0.1",
                Port = this.port,
                TopicPrefix = "alfred",
                ClientId = "alfred-backend-test",
                ReconnectDelaySeconds = 1
            }),
            NullLogger<MqttDeviceProtocol>.Instance);

        await this.protocol.StartAsync(CancellationToken.None);
    }

    private Task PublishAsync(string kind, string payload)
    {
        return this.fakeDevice!.PublishAsync(
            new MqttApplicationMessageBuilder()
                .WithTopic($"alfred/devices/{this.device.Id}/{kind}")
                .WithPayload(payload)
                .WithRetainFlag()
                .Build());
    }

    // Messages are asynchronous: poll the driver for up to 5 seconds.
    private async Task<DeviceState> WaitForStateAsync(Func<DeviceState, bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        DeviceState state;

        do
        {
            state = await this.protocol!.GetStateAsync(this.device, this.plug);
            if (condition(state))
            {
                return state;
            }
            await Task.Delay(50);
        }
        while (DateTime.UtcNow < deadline);

        Assert.Fail($"Unexpected device state: {state.Status}, {state.Readings.Count} reading(s)");
        return state;
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

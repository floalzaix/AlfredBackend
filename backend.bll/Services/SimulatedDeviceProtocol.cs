/**
 * Simulated devices (APP-04): lets an admin test the installation
 * without hardware.
 *
 * It answers for every protocol of the catalog until real drivers
 * exist (APP-07). A simulated device behaves like a real one: it is
 * online once paired, keeps a state (power, brightness, color,
 * position…) that commands change (CTL-01 to CTL-03), and its sensor
 * values move slowly over time. Appliances (EVO-03) run real-time
 * cycles and the fridge holds its target temperature.
 *
 * Registered as a singleton: the state lives in memory. After a
 * restart it is rebuilt from the device id, so it stays stable.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using System.Collections.Concurrent;
using System.Globalization;

namespace Backend.BLL.Services;

//
//  Class
//

public class SimulatedDeviceProtocol(TimeProvider timeProvider) : IDeviceProtocol
{
    //
    //  Properties
    //

    // Settable values per device (power, brightness, position, target).
    private readonly ConcurrentDictionary<Guid, Dictionary<string, double>> states = new();

    // CTL-02: current color of the color lights ("#RRGGBB").
    private readonly ConcurrentDictionary<Guid, string> colors = new();

    // EVO-03: running / paused / finished cycle of each washing machine
    // or dishwasher (no entry = idle).
    private readonly ConcurrentDictionary<Guid, ApplianceCycle> cycles = new();

    //
    //  Methods
    //

    public bool Supports(DeviceProtocol protocol) => true;

    public Task<DeviceState> ConnectAsync(
        Device device,
        CompatibleDevice model,
        CancellationToken cancellationToken = default)
    {
        this.states[device.Id] = InitialState(device.Id, model.Type);
        return this.GetStateAsync(device, model, cancellationToken);
    }

    public Task<DeviceState> GetStateAsync(
        Device device,
        CompatibleDevice model,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, double> state = this.states.GetOrAdd(
            device.Id,
            id => InitialState(id, model.Type));

        IReadOnlyList<DeviceReading> readings = this.Readings(device.Id, model, state);
        if (model.Type == DeviceType.Sensor)
        {
            var measuredAt = timeProvider.GetUtcNow().UtcDateTime;
            readings = readings.Select(reading => reading with { MeasuredAt = measuredAt })
                .ToArray();
        }

        return Task.FromResult(new DeviceState(DeviceStatus.Online, readings));
    }

    public Task<DeviceState> SendCommandAsync(
        Device device,
        CompatibleDevice model,
        DeviceCommand command,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, double> state = this.states.GetOrAdd(
            device.Id,
            id => InitialState(id, model.Type));

        lock (state)
        {
            if (command.Power is bool power)
            {
                state["power"] = power ? 1 : 0;
            }
            if (command.Brightness is int brightness)
            {
                state["brightness"] = brightness;
                // A real dimmer turns on when its brightness is raised.
                if (command.Power is null && brightness > 0)
                {
                    state["power"] = 1;
                }
            }
            if (command.Position is int position)
            {
                state["position"] = position;
            }
            if (command.Target is double target)
            {
                state["target"] = target;
            }
        }

        if (command.Cycle is ApplianceCycleAction action)
        {
            this.ApplyCycle(device.Id, model.Type, action, command.Program);
        }

        if (command.Color is string color)
        {
            this.colors[device.Id] = color.ToUpperInvariant();
        }

        return this.GetStateAsync(device, model, cancellationToken);
    }

    public Task DisconnectAsync(
        Device device,
        CancellationToken cancellationToken = default)
    {
        this.states.TryRemove(device.Id, out _);
        this.colors.TryRemove(device.Id, out _);
        this.cycles.TryRemove(device.Id, out _);
        return Task.CompletedTask;
    }

    //
    //  Helpers
    //

    // Deterministic per device so values survive a restart.
    private static Dictionary<string, double> InitialState(Guid deviceId, DeviceType type)
    {
        var random = new Random(deviceId.GetHashCode());

        return type switch
        {
            DeviceType.Light => new() { ["power"] = 1, ["brightness"] = random.Next(40, 101) },
            DeviceType.Shutter => new() { ["position"] = random.Next(0, 11) * 10 },
            DeviceType.Plug => new() { ["power"] = 1 },
            DeviceType.Thermostat => new() { ["target"] = 19 + random.Next(0, 5) },
            DeviceType.Fridge => new() { ["target"] = 4 },
            _ => new()
        };
    }

    private IReadOnlyList<DeviceReading> Readings(
        Guid deviceId,
        CompatibleDevice model,
        Dictionary<string, double> state)
    {
        lock (state)
        {
            return this.ReadingsLocked(deviceId, model, state);
        }
    }

    private IReadOnlyList<DeviceReading> ReadingsLocked(
        Guid deviceId,
        CompatibleDevice model,
        Dictionary<string, double> state)
    {
        // Slow drift (one cycle per hour) shifted per device.
        double phase = (deviceId.GetHashCode() & 0xFFFF) / 65535.0 * Math.Tau;
        double hours = timeProvider.GetUtcNow().ToUnixTimeSeconds() / 3600.0;
        double wave = Math.Sin(hours * Math.Tau + phase);

        return model.Type switch
        {
            DeviceType.Light when model.SupportsColor =>
            [
                new("power", OnOff(state["power"])),
                new("brightness", Format(state["brightness"]), "%"),
                new("color", this.colors.GetValueOrDefault(deviceId, "#FFD7A0"))
            ],
            DeviceType.Light =>
            [
                new("power", OnOff(state["power"])),
                new("brightness", Format(state["brightness"]), "%")
            ],
            DeviceType.Shutter => [new("position", Format(state["position"]), "%")],
            DeviceType.Sensor =>
            [
                new("temperature", Format(20.5 + 1.5 * wave, 1), "°C"),
                new("humidity", Format(48 + 6 * wave), "%")
            ],
            DeviceType.Plug =>
            [
                new("power", OnOff(state["power"])),
                new("consumption", Format(state["power"] > 0 ? 60 + 25 * wave : 0), "W")
            ],
            DeviceType.Thermostat =>
            [
                new("target", Format(state["target"], 1), "°C"),
                new("temperature", Format(state["target"] - 0.5 + 0.8 * wave, 1), "°C")
            ],
            // EVO-03: the fridge holds its target, the freezer stays near -18 °C.
            DeviceType.Fridge =>
            [
                new("target", Format(state["target"], 1), "°C"),
                new("temperature", Format(state["target"] + 0.4 * wave, 1), "°C"),
                new("freezer", Format(-18 + 0.6 * wave, 1), "°C")
            ],
            DeviceType.WashingMachine or DeviceType.Dishwasher => this.CycleReadings(deviceId),
            _ => []
        };
    }

    /**
     * EVO-03: a cycle behaves like a real machine: it runs for the
     * program's duration in real time, can be paused / resumed, and
     * stays "finished" until the next start or stop. Impossible moves
     * (start while running, resume while not paused…) are refused.
     */
    private void ApplyCycle(Guid deviceId, DeviceType type, ApplianceCycleAction action, string? programName)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        ApplianceCycle? current = this.cycles.GetValueOrDefault(deviceId);
        string status = current?.Status(now) ?? "idle";

        switch (action)
        {
            case ApplianceCycleAction.Start:
                if (status is "running" or "paused")
                {
                    throw new ConflictException("Un cycle est déjà en cours : arrêtez-le avant d'en lancer un autre.");
                }
                ApplianceProgram program = ApplianceCatalog.FindProgram(type, programName)!;
                this.cycles[deviceId] = new ApplianceCycle(program, now, TimeSpan.Zero, null);
                break;

            case ApplianceCycleAction.Pause:
                if (status != "running")
                {
                    throw new ConflictException("Aucun cycle en cours à mettre en pause.");
                }
                this.cycles[deviceId] = current! with { PausedAt = now };
                break;

            case ApplianceCycleAction.Resume:
                if (status != "paused")
                {
                    throw new ConflictException("Aucun cycle en pause à reprendre.");
                }
                // The paused time does not count in the cycle.
                this.cycles[deviceId] = current! with
                {
                    PausedFor = current.PausedFor + (now - current.PausedAt!.Value),
                    PausedAt = null
                };
                break;

            case ApplianceCycleAction.Stop:
                this.cycles.TryRemove(deviceId, out _);
                break;
        }
    }

    // cycle, program, remaining (min) and progress (%); idle shows the cycle only.
    private IReadOnlyList<DeviceReading> CycleReadings(Guid deviceId)
    {
        if (!this.cycles.TryGetValue(deviceId, out ApplianceCycle? cycle))
        {
            return [new("cycle", "idle")];
        }

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        TimeSpan total = TimeSpan.FromMinutes(cycle.Program.Minutes);
        TimeSpan done = cycle.Elapsed(now) > total ? total : cycle.Elapsed(now);

        return
        [
            new("cycle", cycle.Status(now)),
            new("program", cycle.Program.Name),
            new("remaining", Format(Math.Ceiling((total - done).TotalMinutes)), "min"),
            new("progress", Format(100 * done / total), "%")
        ];
    }

    private sealed record ApplianceCycle(
        ApplianceProgram Program,
        DateTime StartedAt,
        TimeSpan PausedFor,
        DateTime? PausedAt)
    {
        public TimeSpan Elapsed(DateTime now) => (this.PausedAt ?? now) - this.StartedAt - this.PausedFor;

        public string Status(DateTime now) =>
            this.PausedAt is not null ? "paused"
            : this.Elapsed(now) >= TimeSpan.FromMinutes(this.Program.Minutes) ? "finished"
            : "running";
    }

    private static string OnOff(double value) => value > 0 ? "on" : "off";

    private static string Format(double value, int decimals = 0) =>
        Math.Round(value, decimals).ToString(CultureInfo.InvariantCulture);
}

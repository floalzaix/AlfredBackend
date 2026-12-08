/**
 * Simulated devices (APP-04): lets an admin test the installation
 * without hardware.
 *
 * It answers for every protocol of the catalog until real drivers
 * exist (APP-07). A simulated device behaves like a real one: it is
 * online once paired, keeps a state (power, brightness, position…)
 * and its sensor values move slowly over time.
 *
 * Registered as a singleton: the state lives in memory. After a
 * restart it is rebuilt from the device id, so it stays stable.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.Models;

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

        return Task.FromResult(new DeviceState(
            DeviceStatus.Online,
            this.Readings(device.Id, model.Type, state)
                .Select(reading => reading with { MeasuredAt = timeProvider.GetUtcNow().UtcDateTime }).ToArray()));
    }

    public Task DisconnectAsync(
        Device device,
        CancellationToken cancellationToken = default)
    {
        this.states.TryRemove(device.Id, out _);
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
            _ => new()
        };
    }

    private IReadOnlyList<DeviceReading> Readings(
        Guid deviceId,
        DeviceType type,
        Dictionary<string, double> state)
    {
        // Slow drift (one cycle per hour) shifted per device.
        double phase = (deviceId.GetHashCode() & 0xFFFF) / 65535.0 * Math.Tau;
        double hours = timeProvider.GetUtcNow().ToUnixTimeSeconds() / 3600.0;
        double wave = Math.Sin(hours * Math.Tau + phase);

        return type switch
        {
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
            _ => []
        };
    }

    private static string OnOff(double value) => value > 0 ? "on" : "off";

    private static string Format(double value, int decimals = 0) =>
        Math.Round(value, decimals).ToString(CultureInfo.InvariantCulture);
}

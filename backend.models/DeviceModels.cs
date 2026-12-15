/**
 * Device models (APP stories).
 *
 * - CompatibleDevice: an entry of the catalog of devices that can
 *   be connected (APP-01). Managed by the superadmin later (SUP-01).
 * - Device: a device connected to a household (APP-02), optionally
 *   placed in one of its rooms.
 * - DeviceState / DeviceReading: what the protocol layer reports
 *   (APP-04). Real and simulated devices answer with the same shape.
 * - DeviceCommand: an action sent to a device (CTL-01 to CTL-03).
 */

//
//  Imports
//

namespace Backend.Models;

//
//  Enums
//

public enum DeviceType
{
    Light,
    Shutter,
    Sensor,
    Plug,
    Thermostat,
    // EVO-03: household appliances.
    Fridge,
    WashingMachine,
    Dishwasher
}

// EVO-03: what can be done with the cycle of a washing machine /
// dishwasher.
public enum ApplianceCycleAction
{
    Start,
    Pause,
    Resume,
    Stop
}

public enum DeviceProtocol
{
    Zigbee,
    ZWave,
    Wifi,
    Mqtt,
    Matter
}

public enum DeviceStatus
{
    Online,
    Offline
}

//
//  Entities
//

public class CompatibleDevice
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    public DeviceType Type { get; set; }

    public DeviceProtocol Protocol { get; set; }

    // CTL-02: color lights accept a color, white ones only brightness.
    public bool SupportsColor { get; set; }

    // Inactive entries stay for already connected devices but are
    // no longer offered (SUP-01 "désactiver une entrée").
    public bool IsActive { get; set; } = true;
}

public class Device
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public Guid? RoomId { get; set; }

    public Guid CompatibleDeviceId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }
}

//
//  Read models
//

/**
 * A connected device with its catalog entry and room name (APP-03).
 */
public class DeviceDetails
{
    public Device Device { get; set; } = new();

    public CompatibleDevice Model { get; set; } = new();

    public string? RoomName { get; set; }
}

/**
 * A device with the live state reported by its protocol.
 */
public record DeviceWithState(DeviceDetails Details, DeviceState State);

public record DeviceReading(string Key, string Value, string? Unit = null, DateTime? MeasuredAt = null);

/** Persisted sensor measurement; moving a device between rooms preserves its history. */
public class SensorReading
{
    public Guid Id { get; set; }
    public Guid DeviceId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public DateTime MeasuredAt { get; set; }
}

public record SensorHistory(string Period, DateTime From, DateTime To, IReadOnlyList<DeviceReading> Readings);

public record DeviceState(
    DeviceStatus Status,
    IReadOnlyList<DeviceReading> Readings
);

/**
 * Only the values to change are set (CTL-01 power, CTL-02 brightness
 * or color, CTL-03 shutter position). Ranges are checked by the API.
 */
public record DeviceCommand(
    bool? Power = null,
    int? Brightness = null,
    string? Color = null,
    int? Position = null,
    // EVO-03: appliance cycle (with its program when starting) and
    // fridge target temperature (°C).
    ApplianceCycleAction? Cycle = null,
    string? Program = null,
    double? Target = null
);

/**
 * EVO-03: a program of a washing machine or dishwasher and its
 * duration, as offered in the UI and in the routine actions.
 */
public record ApplianceProgram(string Name, int Minutes);

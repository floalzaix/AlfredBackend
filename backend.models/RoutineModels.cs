/**
 * Routine models (ROU stories).
 *
 * A routine reads "When <trigger>, if <conditions>, then <actions>":
 * - trigger (ROU-01 / ROU-04 / ROU-07): manual, schedule (time + days)
 *   or a sensor threshold crossing;
 * - conditions (ROU-09): all must hold for the actions to run;
 * - actions (ROU-01): device + target value, run in order.
 * Every execution is kept as a RoutineRun (ROU-08).
 */

//
//  Imports
//

namespace Backend.Models;

//
//  Enums
//

public enum RoutineTriggerType
{
    Manual,
    Schedule,
    SensorThreshold
}

public enum RoutineConditionType
{
    DeviceValue,
    TimeWindow
}

public enum ComparisonOperator
{
    Above,
    Below,
    Equals
}

public enum RoutineRunOrigin
{
    Manual,
    Schedule,
    Threshold
}

public enum RoutineRunStatus
{
    Success,
    PartialFailure,
    Failure,
    ConditionsNotMet
}

//
//  Entities
//

public class Routine
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public string Name { get; set; } = string.Empty;

    // ROU-06: a disabled routine never runs automatically.
    public bool IsEnabled { get; set; } = true;

    public RoutineTriggerType TriggerType { get; set; }

    // Schedule trigger (ROU-04): local time in RoutineConfig.TimeZone.
    public TimeOnly? ScheduleTime { get; set; }

    // Bit (1 << (int)DayOfWeek) per allowed day; 0 means every day.
    public int ScheduleDays { get; set; }

    // Sensor threshold trigger (ROU-07). The device id becomes null if
    // the device is deleted: the trigger then never fires.
    public Guid? TriggerDeviceId { get; set; }

    public string? TriggerReadingKey { get; set; }

    public ComparisonOperator? TriggerOperator { get; set; }

    public double? TriggerValue { get; set; }

    // ROU-07: last known side of the threshold (null = not observed
    // yet). The routine fires only on a false -> true crossing.
    public bool? ThresholdWasMet { get; set; }

    // ROU-04: last scheduled occurrence already handled (UTC), so each
    // occurrence runs once.
    public DateTime? LastScheduledFor { get; set; }

    public DateTime CreatedAt { get; set; }

    // Changing the trigger resets the scheduler state from this date.
    public DateTime UpdatedAt { get; set; }

    public List<RoutineCondition> Conditions { get; set; } = [];

    public List<RoutineAction> Actions { get; set; } = [];
}

public class RoutineCondition
{
    public Guid Id { get; set; }

    public Guid RoutineId { get; set; }

    public int Order { get; set; }

    public RoutineConditionType Type { get; set; }

    // DeviceValue: e.g. temperature Above "21", power Equals "on".
    // Null device (deleted) = condition not met, so nothing runs by surprise.
    public Guid? DeviceId { get; set; }

    public string? ReadingKey { get; set; }

    public ComparisonOperator? Operator { get; set; }

    public string? Value { get; set; }

    // TimeWindow: local times, From > To wraps over midnight.
    public TimeOnly? From { get; set; }

    public TimeOnly? To { get; set; }
}

public class RoutineAction
{
    public Guid Id { get; set; }

    public Guid RoutineId { get; set; }

    public int Order { get; set; }

    // Deleting the device removes the action (APP-06).
    public Guid DeviceId { get; set; }

    public bool? Power { get; set; }

    public int? Brightness { get; set; }

    public string? Color { get; set; }

    public int? Position { get; set; }

    // EVO-03: start a program (scheduled start of a machine), pause /
    // resume / stop a cycle, set the fridge temperature.
    public ApplianceCycleAction? Cycle { get; set; }

    public string? Program { get; set; }

    public double? Target { get; set; }
}

public class RoutineRun
{
    public Guid Id { get; set; }

    public Guid RoutineId { get; set; }

    public DateTime StartedAt { get; set; }

    public RoutineRunOrigin Origin { get; set; }

    // Who launched a manual run (null for automatic runs).
    public Guid? TriggeredByUserId { get; set; }

    public RoutineRunStatus Status { get; set; }

    // Why the run stopped (conditions not met, no action…).
    public string? Message { get; set; }

    public List<RoutineActionResult> Results { get; set; } = [];
}

//
//  Value objects / read models
//

// Stored as JSON in RoutineRun (ROU-03 / ROU-08).
public class RoutineActionResult
{
    public string DeviceName { get; set; } = string.Empty;

    public bool Success { get; set; }

    public string Message { get; set; } = string.Empty;
}

/**
 * A routine with the device names it uses and its last run
 * (ROU-02 list, edit form).
 */
public record RoutineView(
    Routine Routine,
    IReadOnlyDictionary<Guid, string> DeviceNames,
    RoutineRun? LastRun);

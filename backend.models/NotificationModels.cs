/** Persistent notification episodes: one event per condition activation, including after restarts. */
namespace Backend.Models;

public class NotificationState
{
    public Guid DeviceId { get; set; }
    public Guid Revision { get; set; }
    public DateTime ObservedAt { get; set; }
    public bool Offline { get; set; }
    public DateTime? WindowOpenedAt { get; set; }
    public bool WindowAlerted { get; set; }
    public bool HeatingAlerted { get; set; }
}

public class HouseholdNotification
{
    public Guid Id { get; set; }
    public Guid HouseholdId { get; set; }
    public Guid DeviceId { get; set; }
    public DateTime OccurredAt { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public record HouseholdActivity(Guid Id, DateTime OccurredAt, string Username, string Message);

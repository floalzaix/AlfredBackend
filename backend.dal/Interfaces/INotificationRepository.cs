using Backend.Models;

namespace Backend.DAL.Interfaces;

public interface INotificationRepository
{
    Task<List<DeviceDetails>> GetDevicesAsync(CancellationToken cancellationToken);
    Task<NotificationState?> GetStateAsync(Guid deviceId, CancellationToken cancellationToken);
    Task<bool> SaveAsync(NotificationState state, Guid? previousRevision,
        IReadOnlyList<HouseholdNotification> notifications, CancellationToken cancellationToken);
    Task<List<HouseholdNotification>> GetNotificationsAsync(Guid householdId, int offset, CancellationToken cancellationToken);
    Task<List<HouseholdActivity>> GetActivityAsync(Guid householdId, int offset, CancellationToken cancellationToken);
}

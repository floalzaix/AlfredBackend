using Backend.Models;

namespace Backend.BLL.Interfaces;

public interface INotificationService
{
    Task EvaluateAsync(CancellationToken cancellationToken);
    Task<List<HouseholdNotification>> GetNotificationsAsync(Guid userId, Guid householdId, int offset, CancellationToken cancellationToken);
    Task<List<HouseholdActivity>> GetActivityAsync(Guid userId, Guid householdId, int offset, CancellationToken cancellationToken);
}

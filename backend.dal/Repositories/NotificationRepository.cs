/** Commits each observation and its events atomically; concurrent observers cannot duplicate an episode. */
using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;

namespace Backend.DAL.Repositories;

public class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public Task<List<DeviceDetails>> GetDevicesAsync(CancellationToken cancellationToken) =>
        db.Devices.AsNoTracking().Join(db.CompatibleDevices, d => d.CompatibleDeviceId, m => m.Id,
            (d, m) => new DeviceDetails { Device = d, Model = m }).ToListAsync(cancellationToken);

    public Task<NotificationState?> GetStateAsync(Guid deviceId, CancellationToken cancellationToken) =>
        db.Set<NotificationState>().AsNoTracking().SingleOrDefaultAsync(s => s.DeviceId == deviceId, cancellationToken);

    public async Task<bool> SaveAsync(NotificationState state, Guid? previousRevision,
        IReadOnlyList<HouseholdNotification> notifications, CancellationToken cancellationToken)
    {
        if (previousRevision is null) db.Add(state);
        else
        {
            db.Update(state);
            db.Entry(state).Property(s => s.Revision).OriginalValue = previousRevision.Value;
        }
        db.AddRange(notifications);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException) { return false; }
        catch (DbUpdateException) when (previousRevision is null)
        {
            // Only a competing initialization is recoverable. Other database errors remain visible.
            if (!await db.Set<NotificationState>().AsNoTracking().AnyAsync(s => s.DeviceId == state.DeviceId, cancellationToken)) throw;
            return false;
        }
        finally
        {
            db.Entry(state).State = EntityState.Detached;
            foreach (var notification in notifications) db.Entry(notification).State = EntityState.Detached;
        }
    }

    public Task<List<HouseholdNotification>> GetNotificationsAsync(Guid householdId, int offset, CancellationToken cancellationToken) =>
        db.Set<HouseholdNotification>().AsNoTracking().Where(n => n.HouseholdId == householdId)
            .OrderByDescending(n => n.OccurredAt).ThenBy(n => n.Id).Skip(offset).Take(50)
            .Select(n => new HouseholdNotification
            {
                Id = n.Id,
                HouseholdId = n.HouseholdId,
                DeviceId = n.DeviceId,
                Kind = n.Kind,
                Message = n.Message,
                OccurredAt = DateTime.SpecifyKind(n.OccurredAt, DateTimeKind.Utc)
            })
            .ToListAsync(cancellationToken);

    public Task<List<HouseholdActivity>> GetActivityAsync(Guid householdId, int offset, CancellationToken cancellationToken) =>
        db.SupervisionLogs.AsNoTracking().Where(l => l.HouseholdId == householdId)
            .OrderByDescending(l => l.OccurredAt).ThenBy(l => l.Id).Skip(offset).Take(50)
            .Select(l => new HouseholdActivity(l.Id, DateTime.SpecifyKind(l.OccurredAt, DateTimeKind.Utc),
                l.Username ?? "Système", l.Message)).ToListAsync(cancellationToken);
}

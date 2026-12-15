/**
 * Handles the database interactions for the platform administration
 * (SUP-02 to SUP-04).
 */

//
//  Imports
//

using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;

namespace Backend.DAL.Repositories;

//
//  Class
//

public class SupervisionRepository(
    AppDbContext db
) : ISupervisionRepository
{
    //
    //  Methods — households (SUP-02)
    //

    public async Task<List<HouseholdOverview>> GetHouseholdOverviewsAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Household> households = db.Households.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            string lower = search.Trim().ToLower();
            households = households.Where(household => household.Name.ToLower().Contains(lower));
        }

        List<Household> list = await households
            .OrderBy(household => household.Name)
            .ToListAsync(cancellationToken);

        var overviews = new List<HouseholdOverview>(list.Count);
        foreach (Household household in list)
        {
            overviews.Add(await this.OverviewAsync(household, cancellationToken));
        }

        return overviews;
    }

    public async Task<HouseholdOverview?> GetHouseholdOverviewAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        Household? household = await db.Households
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == householdId, cancellationToken);

        return household is null ? null : await this.OverviewAsync(household, cancellationToken);
    }

    public Task<List<HouseholdMemberOverview>> GetHouseholdMembersAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        return db.HouseholdMembers
            .AsNoTracking()
            .Where(member => member.HouseholdId == householdId)
            .Join(db.Users, member => member.UserId, user => user.Id, (member, user) => new { member, user })
            .OrderBy(row => row.user.Username)
            .Select(row => new HouseholdMemberOverview(
                row.user.Id, row.user.Username, row.user.Email, row.member.Role))
            .ToListAsync(cancellationToken);
    }

    //
    //  Methods — accounts (SUP-03)
    //

    public Task<List<UserOverview>> GetUserOverviewsAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        IQueryable<User> users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            string lower = search.Trim().ToLower();
            users = users.Where(user =>
                user.Username.ToLower().Contains(lower) || user.Email.ToLower().Contains(lower));
        }

        return users
            .OrderBy(user => user.Username)
            .Select(user => new UserOverview(
                user.Id,
                user.Username,
                user.Email,
                user.Role,
                user.IsSuspended,
                user.SuspendedAt,
                user.SuspensionReason,
                db.HouseholdMembers.Count(member => member.UserId == user.Id)))
            .ToListAsync(cancellationToken);
    }

    public Task<User?> GetUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return db.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
    }

    public async Task SetSuspensionAsync(User user, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        if (user.IsSuspended)
        {
            // Logged out everywhere at once (ActiveJti check fails).
            await db.UserTokens
                .Where(token => token.UserId == user.Id)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    //
    //  Methods — logs (SUP-04)
    //

    public async Task AddLogAsync(SupervisionLog log, CancellationToken cancellationToken = default)
    {
        if (log.UserId is Guid actor)
            log.Username = await db.Users.Where(u => u.Id == actor).Select(u => u.Username)
                .SingleOrDefaultAsync(cancellationToken) ?? "Compte supprimé";
        db.SupervisionLogs.Add(log);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<List<SupervisionLog>> GetLogsAsync(
        SupervisionLogFilter filter,
        CancellationToken cancellationToken = default)
    {
        IQueryable<SupervisionLog> logs = db.SupervisionLogs.AsNoTracking();

        if (filter.From is DateTime from)
        {
            logs = logs.Where(log => log.OccurredAt >= from);
        }
        if (filter.To is DateTime to)
        {
            logs = logs.Where(log => log.OccurredAt <= to);
        }
        if (filter.Type is SupervisionLogType type)
        {
            logs = logs.Where(log => log.Type == type);
        }
        if (filter.Level is SupervisionLogLevel level)
        {
            logs = logs.Where(log => log.Level == level);
        }

        return logs
            .OrderByDescending(log => log.OccurredAt)
            .Take(filter.Limit)
            .ToListAsync(cancellationToken);
    }

    public Task<int> DeleteLogsOlderThanAsync(DateTime limit, CancellationToken cancellationToken = default)
    {
        return db.SupervisionLogs
            .Where(log => log.OccurredAt < limit)
            .ExecuteDeleteAsync(cancellationToken);
    }

    //
    //  Helpers
    //

    private async Task<HouseholdOverview> OverviewAsync(Household household, CancellationToken cancellationToken)
    {
        var members = await db.HouseholdMembers
            .AsNoTracking()
            .Where(member => member.HouseholdId == household.Id)
            .Join(db.Users, member => member.UserId, user => user.Id, (member, user) => new { member.Role, user.Username })
            .ToListAsync(cancellationToken);

        int deviceCount = await db.Devices.CountAsync(device => device.HouseholdId == household.Id, cancellationToken);

        return new HouseholdOverview(
            household.Id,
            household.Name,
            household.CreatedAt,
            members.Count,
            members.Where(member => member.Role == HouseholdRole.Admin).Select(member => member.Username).OrderBy(name => name).ToList(),
            deviceCount);
    }
}

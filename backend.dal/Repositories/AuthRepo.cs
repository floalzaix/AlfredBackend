/**
 * Handles all the database interactions for the
 * user model.
 */

//
//  Imports
//

namespace Backend.DAL.Repositories;

using Backend.DAL;
using Backend.DAL.Interfaces;
using Backend.Models;

using Microsoft.EntityFrameworkCore;

//
//  Class
//

public class AuthRepo(AppDbContext db) : IAuthRepo
{
    /** Atomic increments preserve failures across concurrent requests, restarts and API instances. */
    public async Task<DateTime?> RecordLoginFailureAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        var windowStart = now.AddMinutes(-15);
        var blockedUntil = now.AddMinutes(15);
        await db.Users.Where(u => u.Id == userId && (u.LoginBlockedUntil == null || u.LoginBlockedUntil <= now))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.FailedLoginCount, u => u.LoginFailureWindowStartedAt == null || u.LoginFailureWindowStartedAt <= windowStart ? 1 : u.FailedLoginCount + 1)
                .SetProperty(u => u.LoginFailureWindowStartedAt, u => u.LoginFailureWindowStartedAt == null || u.LoginFailureWindowStartedAt <= windowStart ? now : u.LoginFailureWindowStartedAt)
                .SetProperty(u => u.LoginBlockedUntil, u => u.LoginFailureWindowStartedAt > windowStart && u.FailedLoginCount >= 4 ? blockedUntil : null), cancellationToken);
        return await db.Users.Where(u => u.Id == userId).Select(u => u.LoginBlockedUntil).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> ResetLoginFailuresAsync(Guid userId, DateTime now, CancellationToken cancellationToken) =>
        await db.Users.Where(u => u.Id == userId && !u.IsSuspended && (u.LoginBlockedUntil == null || u.LoginBlockedUntil <= now))
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.FailedLoginCount, 0)
                .SetProperty(u => u.LoginFailureWindowStartedAt, (DateTime?)null)
                .SetProperty(u => u.LoginBlockedUntil, (DateTime?)null), cancellationToken) == 1;

    public async Task<PersonalDataExport?> GetPersonalDataAsync(Guid userId, DateTime exportedAt, CancellationToken cancellationToken)
    {
        var profile = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new PersonalDataProfile(u.Id, u.Username, u.Email, u.Role, u.IsSuspended))
            .SingleOrDefaultAsync(cancellationToken);
        if (profile is null) return null;
        var households = await db.HouseholdMembers.Where(m => m.UserId == userId)
            .Join(db.Households, m => m.HouseholdId, h => h.Id, (m, h) => new { m, h })
            .OrderBy(row => row.h.Name).ThenBy(row => row.h.Id)
            .Select(row => new PersonalDataHousehold(row.h.Id, row.h.Name,
                DateTime.SpecifyKind(row.h.CreatedAt, DateTimeKind.Utc), row.m.Role.ToString(),
                DateTime.SpecifyKind(row.m.JoinedAt, DateTimeKind.Utc))).ToListAsync(cancellationToken);
        return new(exportedAt, profile, households);
    }
    //
    //  Properties
    //

    private readonly AppDbContext db = db;

    //
    //  Methods
    //

    public async Task CreateUser(User user)
    {
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    public async Task<User?> GetUserByEmail(string email)
    {
        return await db.Users.FirstOrDefaultAsync(u => u.Email == email);
    }

    public async Task CreateUserToken(UserToken userToken)
    {
        db.UserTokens.Add(userToken);
        await db.SaveChangesAsync();
    }

    public async Task<bool> ExistsUserTokenByJti(string jti)
    {
        DateTime now = DateTime.UtcNow;

        return await db.UserTokens.AnyAsync(
            ut => ut.Jti == jti && ut.ExpiresAt > now
        );
    }

    public async Task DeleteUserToken(string jti)
    {
        UserToken? userToken = await db.UserTokens.SingleOrDefaultAsync(
            ut => ut.Jti == jti
        );

        if (userToken is not null)
        {
            db.UserTokens.Remove(userToken);
            await db.SaveChangesAsync();
        }
    }

    public async Task<int> DeleteExpiredUserTokensAsync()
    {
        DateTime now = DateTime.UtcNow;

        return await db.UserTokens
            .Where(ut => ut.ExpiresAt <= now)
            .ExecuteDeleteAsync();
    }

    public async Task<User?> GetUserById(string userId)
    {
        return await db.Users.FindAsync(new Guid(userId));
    }

    public async Task<bool> ExistsUsername(string username, Guid excludedUserId)
    {
        string normalized = username.ToLower();

        return await db.Users.AnyAsync(
            u => u.Id != excludedUserId && u.Username.ToLower() == normalized
        );
    }

    public async Task UpdateUser(User user)
    {
        db.Users.Update(user);
        db.Entry(user).Property(u => u.FailedLoginCount).IsModified = false;
        db.Entry(user).Property(u => u.LoginFailureWindowStartedAt).IsModified = false;
        db.Entry(user).Property(u => u.LoginBlockedUntil).IsModified = false;
        await db.SaveChangesAsync();
    }

    public async Task DeleteUserTokensExcept(Guid userId, string keptJti)
    {
        await db.UserTokens
            .Where(ut => ut.UserId == userId && ut.Jti != keptJti)
            .ExecuteDeleteAsync();
    }

    public async Task<List<string>> GetHouseholdsWhereLastAdmin(Guid userId)
    {
        return await db.HouseholdMembers
            .Where(m => m.UserId == userId && m.Role == HouseholdRole.Admin)
            .Where(m => !db.HouseholdMembers.Any(other =>
                other.HouseholdId == m.HouseholdId
                && other.UserId != userId
                && other.Role == HouseholdRole.Admin))
            .Join(
                db.Households,
                m => m.HouseholdId,
                h => h.Id,
                (m, h) => h.Name)
            .OrderBy(name => name)
            .ToListAsync();
    }

    public async Task DeleteUser(User user)
    {
        db.Users.Remove(user);
        await db.SaveChangesAsync();
    }
}

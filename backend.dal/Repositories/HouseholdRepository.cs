/**
 * Handles the database interactions for the
 * household and household member models.
 */

//
//  Imports
//

using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.EntityFrameworkCore;

using Npgsql;

using System.Data;

namespace Backend.DAL.Repositories;

//
//  Class
//

public class HouseholdRepository(
    AppDbContext db
) : IHouseholdRepository
{
    //
    //  Methods
    //

    /**
     * The membership check and deletion share a serializable transaction so
     * two administrators cannot both leave using the same membership snapshot.
     */
    public async Task<HouseholdLeaveResult> LeaveHouseholdAsync(
        Guid householdId, Guid userId, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var membership = await db.HouseholdMembers
                .SingleOrDefaultAsync(m => m.HouseholdId == householdId && m.UserId == userId,
                    cancellationToken);

            if (membership is null)
                return HouseholdLeaveResult.NotMember;

            // This guard must be evaluated inside the same transaction as the write.
            if (membership.Role == HouseholdRole.Admin && !await db.HouseholdMembers
                .AnyAsync(m => m.HouseholdId == householdId && m.UserId != userId &&
                    m.Role == HouseholdRole.Admin, cancellationToken))
                return HouseholdLeaveResult.LastAdmin;

            db.HouseholdMembers.Remove(membership);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return HouseholdLeaveResult.Left;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            return HouseholdLeaveResult.ConcurrentChange;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            return HouseholdLeaveResult.ConcurrentChange;
        }
    }

    public async Task<IReadOnlyList<HouseholdListItem>> GetHouseholdsForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await db.HouseholdMembers
            .AsNoTracking()
            .Where(member => member.UserId == userId)
            .Join(
                db.Households.AsNoTracking(),
                member => member.HouseholdId,
                household => household.Id,
                (member, household) => new { member, household })
            .OrderByDescending(row => row.household.CreatedAt)
            .Select(row => new HouseholdListItem(
                row.household.Id,
                row.household.Name,
                row.household.CreatedAt,
                row.member.Role))
            .ToListAsync(cancellationToken);
    }

    public async Task<Household> CreateHouseholdWithAdminAsync(
        Household household,
        HouseholdMember adminMembership,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);
        db.Households.Add(household);
        db.HouseholdMembers.Add(adminMembership);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return household;
    }

    public async Task<bool> UpdateHouseholdAsync(
        Guid householdId,
        Guid userId,
        string name,
        CancellationToken cancellationToken = default)
    {
        var household = await db.Households
            .Where(item => item.Id == householdId)
            .Where(item => db.HouseholdMembers.Any(member =>
                member.HouseholdId == item.Id
                && member.UserId == userId
                && member.Role == HouseholdRole.Admin))
            .SingleOrDefaultAsync(cancellationToken);

        if (household is null)
        {
            return false;
        }

        household.Name = name;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteHouseholdAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var household = await db.Households
            .Where(item => item.Id == householdId)
            .Where(item => db.HouseholdMembers.Any(member =>
                member.HouseholdId == item.Id
                && member.UserId == userId
                && member.Role == HouseholdRole.Admin))
            .SingleOrDefaultAsync(cancellationToken);

        if (household is null)
        {
            return false;
        }

        db.Households.Remove(household);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<HouseholdMember?> GetMemberAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return db.HouseholdMembers.SingleOrDefaultAsync(
            m => m.HouseholdId == householdId && m.UserId == userId,
            cancellationToken);
    }

    public Task<HouseholdMemberInfo[]> ListMembersForUserAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var accessibleHouseholdIds = db.HouseholdMembers
            .Where(membership => membership.UserId == userId)
            .Select(membership => membership.HouseholdId);

        return db.HouseholdMembers
            .Where(membership =>
                membership.HouseholdId == householdId
                && accessibleHouseholdIds.Contains(membership.HouseholdId))
            .Join(
                db.Users,
                membership => membership.UserId,
                user => user.Id,
                (membership, user) => new { membership, user })
            .OrderBy(row => row.user.Username)
            .ThenBy(row => row.user.Id)
            .Select(row => new HouseholdMemberInfo(
                row.membership.UserId,
                row.user.Username,
                row.membership.Role))
            .ToArrayAsync(cancellationToken);
    }

    public Task<HouseholdInvitationState?> GetInvitationStateAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return db.HouseholdMembers
            .Where(member =>
                member.HouseholdId == householdId && member.UserId == userId)
            .Join(
                db.Households,
                member => member.HouseholdId,
                household => household.Id,
                (member, household) => new HouseholdInvitationState(
                    member.Role,
                    household.InvitationCode,
                    household.InvitationCodeExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> TrySetInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = await db.Households
                .Where(household => household.Id == householdId)
                .Where(household =>
                    household.InvitationCode == null
                    || household.InvitationCodeExpiresAt == null
                    || household.InvitationCodeExpiresAt <= DateTime.UtcNow)
                .Where(household => db.HouseholdMembers.Any(member =>
                    member.HouseholdId == household.Id
                    && member.UserId == userId
                    && member.Role == HouseholdRole.Admin))
                .ExecuteUpdateAsync(
                    update => update
                        .SetProperty(h => h.InvitationCode, code)
                        .SetProperty(
                            h => h.InvitationCodeExpiresAt,
                            DateTime.UtcNow.AddHours(24)),
                    cancellationToken);

            return updated == 1;
        }
        catch (PostgresException ex) when (
            ex.SqlState == PostgresErrorCodes.UniqueViolation
            && ex.ConstraintName == "IX_Households_InvitationCode")
        {
            return false;
        }
    }

    public async Task<Guid?> AddMemberByCodeAsync(
        string code,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        // Conditional update locks the household until membership commits.
        var activeInvitation = db.Households.Where(household =>
            household.InvitationCode == code
            && household.InvitationCodeExpiresAt > DateTime.UtcNow);

        var locked = await activeInvitation.ExecuteUpdateAsync(
            update => update.SetProperty(
                household => household.InvitationCode,
                household => household.InvitationCode),
            cancellationToken);

        if (locked == 0)
        {
            return null;
        }

        var householdId = await db.Households
            .Where(household => household.InvitationCode == code)
            .Select(household => household.Id)
            .SingleAsync(cancellationToken);

        db.HouseholdMembers.Add(new HouseholdMember
        {
            HouseholdId = householdId,
            UserId = userId,
            Role = HouseholdRole.Member,
            JoinedAt = DateTime.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "PK_HouseholdMembers"
            })
        {
            throw new ConflictException("Vous êtes déjà membre de ce foyer.");
        }

        await transaction.CommitAsync(cancellationToken);
        return householdId;
    }

    public async Task ChangeMemberRoleAsync(
        Guid householdId,
        Guid actorUserId,
        Guid targetUserId,
        HouseholdRole role,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        await this.LockAndRequireAdminAsync(
            householdId,
            actorUserId,
            cancellationToken);

        var member = await db.HouseholdMembers.SingleOrDefaultAsync(
            m => m.HouseholdId == householdId && m.UserId == targetUserId,
            cancellationToken)
            ?? throw new NotFoundException("Membre introuvable.");

        if (member.Role == HouseholdRole.Admin
            && role == HouseholdRole.Member
            && await db.HouseholdMembers.CountAsync(
                m => m.HouseholdId == householdId
                    && m.Role == HouseholdRole.Admin,
                cancellationToken) <= 1)
        {
            throw new ConflictException(
                "Le dernier administrateur ne peut pas être rétrogradé.");
        }

        member.Role = role;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RemoveMemberAsync(
        Guid householdId,
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        await this.LockAndRequireAdminAsync(
            householdId,
            actorUserId,
            cancellationToken);

        if (actorUserId == targetUserId)
        {
            throw new ConflictException(
                "Vous ne pouvez pas vous retirer par cette action.");
        }

        var member = await db.HouseholdMembers.SingleOrDefaultAsync(
            m => m.HouseholdId == householdId && m.UserId == targetUserId,
            cancellationToken)
            ?? throw new NotFoundException("Membre introuvable.");

        if (member.Role == HouseholdRole.Admin
            && await db.HouseholdMembers.CountAsync(
                m => m.HouseholdId == householdId
                    && m.Role == HouseholdRole.Admin,
                cancellationToken) <= 1)
        {
            throw new ConflictException(
                "Le dernier administrateur ne peut pas être retiré.");
        }

        db.HouseholdMembers.Remove(member);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReplaceInvitationCodeAsync(
        Guid householdId,
        Guid actorUserId,
        string? code,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        await this.LockAndRequireAdminAsync(
            householdId,
            actorUserId,
            cancellationToken);

        var household = await db.Households.SingleAsync(
            h => h.Id == householdId,
            cancellationToken);

        household.InvitationCode = code;
        household.InvitationCodeExpiresAt = code is null
            ? null
            : DateTime.UtcNow.AddHours(24);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "IX_Households_InvitationCode"
            })
        {
            throw new ConflictException(
                "Impossible de générer un code d’invitation unique.");
        }
    }

    private async Task LockAndRequireAdminAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var locked = await db.Households
            .Where(h => h.Id == householdId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(h => h.Name, h => h.Name),
                cancellationToken);

        if (locked == 0)
        {
            throw new NotFoundException("Foyer introuvable.");
        }

        var role = await db.HouseholdMembers
            .Where(m => m.HouseholdId == householdId && m.UserId == userId)
            .Select(m => (HouseholdRole?)m.Role)
            .SingleOrDefaultAsync(cancellationToken);

        if (role != HouseholdRole.Admin)
        {
            throw new ForbiddenException(
                "Seul un administrateur peut gérer le foyer.");
        }
    }
}

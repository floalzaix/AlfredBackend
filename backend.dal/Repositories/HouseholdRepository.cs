using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Backend.DAL.Repositories;

public class HouseholdRepository(AppDbContext db) : IHouseholdRepository {
    public async Task<Guid?> AddMemberByCodeAsync(string code, Guid userId) {
        await using var transaction = await db.Database.BeginTransactionAsync();
        // The conditional update locks the household until the membership commits.
        var activeInvitation = db.Households
            .Where(household => household.InvitationCode == code &&
                household.InvitationCodeExpiresAt > DateTime.UtcNow);
        var locked = await activeInvitation.ExecuteUpdateAsync(
            update => update.SetProperty(household => household.InvitationCode, household => household.InvitationCode));
        if (locked == 0) return null;

        var householdId = await db.Households
            .Where(household => household.InvitationCode == code)
            .Select(household => household.Id)
            .SingleAsync();
        db.HouseholdMembers.Add(new HouseholdMember {
            HouseholdId = householdId,
            UserId = userId,
            Role = HouseholdRole.Member,
            JoinedAt = DateTime.UtcNow
        });
        try {
            await db.SaveChangesAsync();
        } catch (DbUpdateException ex) when (ex.InnerException is PostgresException {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "PK_HouseholdMembers"
        }) {
            throw new ConflictException("Vous Ãªtes dÃ©jÃ  membre de ce foyer.");
        }

        await transaction.CommitAsync();
        return householdId;
    }

    public Task<HouseholdInvitationState?> GetStateAsync(Guid householdId, Guid userId) =>
        db.HouseholdMembers
            .Where(member => member.HouseholdId == householdId && member.UserId == userId)
            .Join(db.Households, member => member.HouseholdId, household => household.Id,
                (member, household) => new HouseholdInvitationState(member.Role, household.InvitationCode, household.InvitationCodeExpiresAt))
            .SingleOrDefaultAsync();

    public async Task<bool> TrySetCodeAsync(Guid householdId, Guid userId, string code) {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAndAuthorizeAsync(householdId, userId);
        try {
            var updated = await db.Households
                .Where(h => h.Id == householdId && (h.InvitationCode == null || h.InvitationCodeExpiresAt == null || h.InvitationCodeExpiresAt <= DateTime.UtcNow) &&
                    db.HouseholdMembers.Any(m => m.HouseholdId == h.Id &&
                        m.UserId == userId && m.Role == HouseholdRole.Admin))
                .ExecuteUpdateAsync(update => update.SetProperty(h => h.InvitationCode, code)
                    .SetProperty(h => h.InvitationCodeExpiresAt, DateTime.UtcNow.AddHours(24)));
            await tx.CommitAsync();
            return updated == 1;
        } catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation &&
            ex.ConstraintName == "IX_Households_InvitationCode") {
            return false;
        }
    }
    // All membership and invitation changes take the same household row lock as redemption.
    private async Task LockAndAuthorizeAsync(Guid householdId, Guid userId) {
        var locked = await db.Households.Where(h => h.Id == householdId)
            .ExecuteUpdateAsync(update => update.SetProperty(h => h.Name, h => h.Name));
        if (locked == 0) throw new NotFoundException("Foyer introuvable.");
        var role = await db.HouseholdMembers.Where(m => m.HouseholdId == householdId && m.UserId == userId)
            .Select(m => (HouseholdRole?)m.Role).SingleOrDefaultAsync();
        if (role != HouseholdRole.Admin) throw new ForbiddenException("Seul un administrateur peut gérer le foyer.");
    }

    public async Task<IReadOnlyList<HouseholdMemberInfo>> ListMembersAsync(Guid householdId, Guid userId) {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAndAuthorizeAsync(householdId, userId);
        var members = await db.HouseholdMembers.Where(m => m.HouseholdId == householdId)
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new HouseholdMemberInfo(m.UserId, u.Username, m.Role)).ToListAsync();
        await tx.CommitAsync();
        return members;
    }

    public async Task ChangeRoleAsync(Guid householdId, Guid userId, Guid targetId, HouseholdRole role) {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAndAuthorizeAsync(householdId, userId);
        var member = await db.HouseholdMembers.SingleOrDefaultAsync(m => m.HouseholdId == householdId && m.UserId == targetId)
            ?? throw new NotFoundException("Membre introuvable.");
        if (member.Role == HouseholdRole.Admin && role == HouseholdRole.Member &&
            await db.HouseholdMembers.CountAsync(m => m.HouseholdId == householdId && m.Role == HouseholdRole.Admin) <= 1)
            throw new ConflictException("Le dernier administrateur ne peut pas être rétrogradé.");
        member.Role = role;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task RemoveMemberAsync(Guid householdId, Guid userId, Guid targetId) {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAndAuthorizeAsync(householdId, userId);
        if (userId == targetId) throw new ConflictException("Vous ne pouvez pas vous retirer par cette action.");
        var member = await db.HouseholdMembers.SingleOrDefaultAsync(m => m.HouseholdId == householdId && m.UserId == targetId)
            ?? throw new NotFoundException("Membre introuvable.");
        db.HouseholdMembers.Remove(member);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task ReplaceCodeAsync(Guid householdId, Guid userId, string? code) {
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAndAuthorizeAsync(householdId, userId);
        var household = await db.Households.SingleAsync(h => h.Id == householdId);
        household.InvitationCode = code;
        household.InvitationCodeExpiresAt = code is null ? null : DateTime.UtcNow.AddHours(24);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}

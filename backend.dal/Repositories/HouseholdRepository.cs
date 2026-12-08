using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Backend.DAL.Repositories;

public class HouseholdRepository(AppDbContext db) : IHouseholdRepository {
    public async Task<Guid?> AddMemberByCodeAsync(string code, Guid userId) {
        await using var transaction = await db.Database.BeginTransactionAsync();
        // Keep the invitation active until the membership insert commits.
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" FROM "Households" WHERE "InvitationCode" = {code} AND "InvitationCodeExpiresAt" > now() FOR SHARE
            """).ToListAsync();
        if (ids.Count == 0) return null;

        var householdId = ids.Single();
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
            throw new ConflictException("Vous êtes déjà membre de ce foyer.");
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
        try {
            var updated = await db.Households
                .Where(h => h.Id == householdId && (h.InvitationCode == null || h.InvitationCodeExpiresAt == null || h.InvitationCodeExpiresAt <= DateTime.UtcNow) &&
                    db.HouseholdMembers.Any(m => m.HouseholdId == h.Id &&
                        m.UserId == userId && m.Role == HouseholdRole.Admin))
                .ExecuteUpdateAsync(update => update.SetProperty(h => h.InvitationCode, code)
                    .SetProperty(h => h.InvitationCodeExpiresAt, DateTime.UtcNow.AddHours(24)));
            return updated == 1;
        } catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation &&
            ex.ConstraintName == "IX_Households_InvitationCode") {
            return false;
        }
    }
}

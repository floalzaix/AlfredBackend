/**
 * Persistence contract for households and memberships.
 *
 * Covers CRUD, member listing, invitation codes, and the
 * membership lookup used by the Room feature.
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.DAL.Interfaces;

//
//  Interface
//

public interface IHouseholdRepository
{
    Task<HouseholdLeaveResult> LeaveHouseholdAsync(
        Guid householdId, Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HouseholdListItem>> GetHouseholdsForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Household> CreateHouseholdWithAdminAsync(
        Household household,
        HouseholdMember adminMembership,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateHouseholdAsync(
        Guid householdId,
        Guid userId,
        string name,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteHouseholdAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<HouseholdMember?> GetMemberAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<HouseholdMemberInfo[]> ListMembersForUserAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<HouseholdInvitationState?> GetInvitationStateAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> TrySetInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        string code,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks an active invitation and adds the user as Member.
    /// Returns null when the code is missing or expired.
    /// </summary>
    Task<Guid?> AddMemberByCodeAsync(
        string code,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task ChangeMemberRoleAsync(
        Guid householdId,
        Guid actorUserId,
        Guid targetUserId,
        HouseholdRole role,
        CancellationToken cancellationToken = default);

    Task RemoveMemberAsync(
        Guid householdId,
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces or clears the invitation code (admin only).
    /// Pass null to revoke.
    /// </summary>
    Task ReplaceInvitationCodeAsync(
        Guid householdId,
        Guid actorUserId,
        string? code,
        CancellationToken cancellationToken = default);
}

using Backend.Models;

namespace Backend.BLL.Interfaces;

public interface IHouseholdService
{
    Task LeaveHouseholdAsync(
        Guid householdId, Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HouseholdListItem>> GetHouseholdsForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Household> CreateHouseholdAsync(
        string name,
        Guid creatorUserId,
        CancellationToken cancellationToken = default);

    Task UpdateHouseholdAsync(
        Guid householdId,
        Guid userId,
        string name,
        CancellationToken cancellationToken = default);

    Task DeleteHouseholdAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<HouseholdMemberInfo[]> ListMembersAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<string> GetOrGenerateInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Guid> JoinByInvitationCodeAsync(
        string invitationCode,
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

    Task<string> RegenerateInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task RevokeInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default);
}

using Backend.Models;

namespace Backend.DAL.Interfaces;

public sealed record HouseholdInvitationState(HouseholdRole Role, string? Code, DateTime? ExpiresAt);

public sealed record HouseholdMemberInfo(Guid UserId, string Username, HouseholdRole Role);

public interface IHouseholdRepository {
    Task<IReadOnlyList<HouseholdMemberInfo>> ListMembersAsync(Guid householdId, Guid userId);
    Task ChangeRoleAsync(Guid householdId, Guid userId, Guid targetId, HouseholdRole role);
    Task RemoveMemberAsync(Guid householdId, Guid userId, Guid targetId);
    Task ReplaceCodeAsync(Guid householdId, Guid userId, string? code);
    Task<HouseholdInvitationState?> GetStateAsync(Guid householdId, Guid userId);
    Task<bool> TrySetCodeAsync(Guid householdId, Guid userId, string code);
    Task<Guid?> AddMemberByCodeAsync(string code, Guid userId);
}

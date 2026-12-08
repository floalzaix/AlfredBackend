using Backend.Models;

namespace Backend.DAL.Interfaces;

public sealed record HouseholdInvitationState(HouseholdRole Role, string? Code, DateTime? ExpiresAt);

public interface IHouseholdRepository {
    Task<HouseholdInvitationState?> GetStateAsync(Guid householdId, Guid userId);
    Task<bool> TrySetCodeAsync(Guid householdId, Guid userId, string code);
    Task<Guid?> AddMemberByCodeAsync(string code, Guid userId);
}

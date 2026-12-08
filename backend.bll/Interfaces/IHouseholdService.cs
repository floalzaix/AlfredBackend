using Backend.DAL.Interfaces;
using Backend.Models;

namespace Backend.BLL.Interfaces;

public interface IHouseholdService {
    Task<IReadOnlyList<HouseholdMemberInfo>> ListMembersAsync(Guid householdId, Guid userId);
    Task ChangeRoleAsync(Guid householdId, Guid userId, Guid targetId, HouseholdRole role);
    Task RemoveMemberAsync(Guid householdId, Guid userId, Guid targetId);
    Task<string> RegenerateAsync(Guid householdId, Guid userId);
    Task RevokeAsync(Guid householdId, Guid userId);
    Task<string> GetOrGenerateAsync(Guid householdId, Guid userId);
    Task<Guid> JoinAsync(string invitationCode, Guid userId);
}

using System.Security.Cryptography;
using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

namespace Backend.BLL.Services;

public class HouseholdService(IHouseholdRepository repository) : IHouseholdService {
    public Task<IReadOnlyList<HouseholdMemberInfo>> ListMembersAsync(Guid householdId, Guid userId) => repository.ListMembersAsync(householdId, userId);
    public Task ChangeRoleAsync(Guid householdId, Guid userId, Guid targetId, HouseholdRole role) => repository.ChangeRoleAsync(householdId, userId, targetId, role);
    public Task RemoveMemberAsync(Guid householdId, Guid userId, Guid targetId) => repository.RemoveMemberAsync(householdId, userId, targetId);
    public Task RevokeAsync(Guid householdId, Guid userId) => repository.ReplaceCodeAsync(householdId, userId, null);
    public async Task<string> RegenerateAsync(Guid householdId, Guid userId) {
        var code = RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 16);
        await repository.ReplaceCodeAsync(householdId, userId, code);
        return code;
    }

    // Redeem an active invitation and add the authenticated user as a member.
    public async Task<Guid> JoinAsync(string invitationCode, Guid userId) =>
        await repository.AddMemberByCodeAsync(invitationCode.ToUpperInvariant(), userId)
            ?? throw new NotFoundException("Code d’invitation invalide ou expiré.");

    // Return the active code or create one valid for 24 hours for a household administrator.
    public async Task<string> GetOrGenerateAsync(Guid householdId, Guid userId) {
        while (true) {
            var state = await repository.GetStateAsync(householdId, userId)
                ?? throw new NotFoundException("Foyer introuvable.");
            if (state.Role != HouseholdRole.Admin)
                throw new ForbiddenException("Seul un administrateur du foyer peut générer un code d’invitation.");
            if (state.Code is not null && state.ExpiresAt > DateTime.UtcNow) return state.Code;

            var code = RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 16);
            if (await repository.TrySetCodeAsync(householdId, userId, code)) return code;
            // Another request set the code, membership changed, or the unique index rejected a collision.
        }
    }
}

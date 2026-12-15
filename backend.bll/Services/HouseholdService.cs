/**
 * Business rules for households: CRUD, member listing,
 * and invitation codes (generate / redeem).
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using System.Security.Cryptography;

namespace Backend.BLL.Services;

//
//  Class
//

public class HouseholdService(
    IHouseholdRepository householdRepository,
    ISupervisionLogger? supervisionLogger = null
) : IHouseholdService
{
    /** Removes only the caller's membership; a household must retain an administrator. */
    public async Task LeaveHouseholdAsync(
        Guid householdId, Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await householdRepository.LeaveHouseholdAsync(
            householdId, userId, cancellationToken);

        switch (result)
        {
            case HouseholdLeaveResult.NotMember:
                throw new NotFoundException("Foyer introuvable ou vous n'en êtes pas membre.");
            case HouseholdLeaveResult.LastAdmin:
                throw new ConflictException(
                    "Vous êtes le dernier administrateur de ce foyer. Promouvez un autre membre ou supprimez le foyer avant de le quitter.");
            case HouseholdLeaveResult.ConcurrentChange:
                throw new ConflictException("Les membres du foyer ont changé. Veuillez réessayer.");
        }
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, "A quitté le foyer.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    private const string InvitationAlphabet =
        "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public Task<IReadOnlyList<HouseholdListItem>> GetHouseholdsForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return householdRepository.GetHouseholdsForUserAsync(
            userId,
            cancellationToken);
    }

    public async Task<Household> CreateHouseholdAsync(
        string name,
        Guid creatorUserId,
        CancellationToken cancellationToken = default)
    {
        var normalizedName = name.Trim();
        var now = DateTime.UtcNow;
        var household = new Household
        {
            Id = Guid.NewGuid(),
            Name = normalizedName,
            InvitationCode = null,
            InvitationCodeExpiresAt = null,
            CreatedAt = now
        };

        var adminMembership = new HouseholdMember
        {
            HouseholdId = household.Id,
            UserId = creatorUserId,
            Role = HouseholdRole.Admin,
            JoinedAt = now
        };

        var created = await householdRepository.CreateHouseholdWithAdminAsync(
            household,
            adminMembership,
            cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Foyer « {household.Name} » créé.", creatorUserId, household.Id, cancellationToken) ?? Task.CompletedTask);
        return created;
    }

    /**
     * FOY-03: rename a household (household admin only).
     *
     * Not a member -> 404, so the API does not reveal whether the
     * household exists. Member without the Admin role -> 403.
     */
    public async Task UpdateHouseholdAsync(
        Guid householdId,
        Guid userId,
        string name,
        CancellationToken cancellationToken = default)
    {
        var member = await householdRepository.GetMemberAsync(
            householdId,
            userId,
            cancellationToken)
            ?? throw new NotFoundException("Foyer introuvable.");

        if (member.Role != HouseholdRole.Admin)
        {
            throw new ForbiddenException(
                "Seul un administrateur du foyer peut modifier son nom.");
        }

        // The repository re-checks the Admin role in the same query,
        // so a demotion between the two calls still ends in 404.
        var updated = await householdRepository.UpdateHouseholdAsync(
            householdId,
            userId,
            name.Trim(),
            cancellationToken);

        if (!updated)
        {
            throw new NotFoundException(
                "Foyer introuvable ou droits insuffisants.");
        }
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Foyer renommé « {name.Trim()} ».", userId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    public async Task DeleteHouseholdAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var deleted = await householdRepository.DeleteHouseholdAsync(
            householdId,
            userId,
            cancellationToken);

        if (!deleted)
        {
            throw new NotFoundException(
                "Foyer introuvable ou droits insuffisants.");
        }
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, "Foyer supprimé.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    public async Task<HouseholdMemberInfo[]> ListMembersAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var members = await householdRepository.ListMembersForUserAsync(
            householdId,
            userId,
            cancellationToken);

        // An accessible household always includes the requesting user.
        if (members.Length == 0)
        {
            throw new NotFoundException(
                "Foyer introuvable ou inaccessible.");
        }

        return members;
    }

    // Return the active code or create one valid for 24 hours.
    public async Task<string> GetOrGenerateInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var state = await householdRepository.GetInvitationStateAsync(
                householdId,
                userId,
                cancellationToken)
                ?? throw new NotFoundException("Foyer introuvable.");

            if (state.Role != HouseholdRole.Admin)
            {
                throw new ForbiddenException(
                    "Seul un administrateur du foyer peut générer un code d’invitation.");
            }

            if (state.Code is not null
                && state.ExpiresAt > DateTime.UtcNow)
            {
                return state.Code;
            }

            var code = RandomNumberGenerator.GetString(
                InvitationAlphabet,
                16);

            if (await householdRepository.TrySetInvitationCodeAsync(
                    householdId,
                    userId,
                    code,
                    cancellationToken))
            {
                await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, "Code d’invitation généré.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
                return code;
            }

            // Another request set the code, membership changed,
            // or the unique index rejected a collision.
        }
    }

    public async Task<Guid> JoinByInvitationCodeAsync(
        string invitationCode,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var householdId = await householdRepository.AddMemberByCodeAsync(
            invitationCode.ToUpperInvariant(),
            userId,
            cancellationToken);

        if (householdId is null)
        {
            throw new NotFoundException(
                "Code d’invitation invalide ou expiré.");
        }

        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, "A rejoint le foyer.", userId, householdId.Value, cancellationToken) ?? Task.CompletedTask);
        return householdId.Value;
    }

    public async Task ChangeMemberRoleAsync(
        Guid householdId,
        Guid actorUserId,
        Guid targetUserId,
        HouseholdRole role,
        CancellationToken cancellationToken = default)
    {
        await householdRepository.ChangeMemberRoleAsync(
            householdId,
            actorUserId,
            targetUserId,
            role,
            cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Rôle du membre {targetUserId} changé en {role}.", actorUserId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    public async Task RemoveMemberAsync(
        Guid householdId,
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        await householdRepository.RemoveMemberAsync(
            householdId,
            actorUserId,
            targetUserId,
            cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, $"Membre {targetUserId} retiré du foyer.", actorUserId, householdId, cancellationToken) ?? Task.CompletedTask);
    }

    public async Task<string> RegenerateInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var code = RandomNumberGenerator.GetString(
                InvitationAlphabet,
                16);

            try
            {
                await householdRepository.ReplaceInvitationCodeAsync(
                    householdId,
                    userId,
                    code,
                    cancellationToken);
                await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, "Code d’invitation généré.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
                return code;
            }
            catch (ConflictException)
            {
                // Unique index collision on InvitationCode: retry.
            }
        }
    }

    public async Task RevokeInvitationCodeAsync(
        Guid householdId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await householdRepository.ReplaceInvitationCodeAsync(
            householdId,
            userId,
            null,
            cancellationToken);
        await (supervisionLogger?.LogAsync(SupervisionLogType.Device, SupervisionLogLevel.Info, "Code d’invitation révoqué.", userId, householdId, cancellationToken) ?? Task.CompletedTask);
    }
}

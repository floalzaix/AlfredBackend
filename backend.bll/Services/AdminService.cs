/**
 * Platform administration (SUP-02 to SUP-04). See IAdminService.
 */

//
//  Imports
//

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

namespace Backend.BLL.Services;

//
//  Class
//

public class AdminService(
    ISupervisionRepository supervisionRepository,
    IDeviceRepository deviceRepository,
    IDeviceService deviceService,
    ISupervisionLogger supervisionLogger,
    TimeProvider timeProvider
) : IAdminService
{
    //
    //  Properties
    //

    public const int MaxLogs = 500;
    public static readonly TimeSpan LogRetention = TimeSpan.FromDays(30);

    //
    //  Methods — SUP-02 (read-only)
    //

    public Task<List<HouseholdOverview>> GetHouseholdsAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        return supervisionRepository.GetHouseholdOverviewsAsync(search, cancellationToken);
    }

    /**
     * Members and devices with their live state, for maintenance.
     * Reads only: no command is ever sent from here.
     */
    public async Task<HouseholdMaintenanceView> GetHouseholdAsync(
        Guid householdId,
        CancellationToken cancellationToken = default)
    {
        HouseholdOverview household = await supervisionRepository
            .GetHouseholdOverviewAsync(householdId, cancellationToken)
            ?? throw new NotFoundException("Foyer introuvable.");

        List<HouseholdMemberOverview> members = await supervisionRepository
            .GetHouseholdMembersAsync(householdId, cancellationToken);

        var devices = new List<DeviceWithState>();
        foreach (DeviceDetails details in await deviceRepository.GetDetailsByHouseholdAsync(householdId, cancellationToken))
        {
            devices.Add(new DeviceWithState(details, await deviceService.ReadStateAsync(details, cancellationToken)));
        }

        return new HouseholdMaintenanceView(household, members, devices);
    }

    //
    //  Methods — SUP-03
    //

    public Task<List<UserOverview>> GetUsersAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        return supervisionRepository.GetUserOverviewsAsync(search, cancellationToken);
    }

    /**
     * Suspends (tokens revoked, login refused) or reactivates an
     * account. A platform admin cannot suspend themself nor another
     * platform admin, so the platform always keeps its administrators.
     */
    public async Task<UserOverview> SetSuspensionAsync(
        Guid adminId,
        Guid userId,
        bool isSuspended,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        User user = await supervisionRepository.GetUserAsync(userId, cancellationToken)
            ?? throw new NotFoundException("Compte introuvable.");

        if (isSuspended && user.Id == adminId)
        {
            throw new ConflictException("Vous ne pouvez pas suspendre votre propre compte.");
        }
        if (isSuspended && user.Role == "Admin")
        {
            throw new ConflictException("Un administrateur de la plateforme ne peut pas être suspendu.");
        }

        if (user.IsSuspended != isSuspended)
        {
            user.IsSuspended = isSuspended;
            user.SuspendedAt = isSuspended ? timeProvider.GetUtcNow().UtcDateTime : null;
            user.SuspensionReason = isSuspended && !string.IsNullOrWhiteSpace(reason) ? reason.Trim() : null;
            await supervisionRepository.SetSuspensionAsync(user, cancellationToken);

            await supervisionLogger.LogAsync(
                SupervisionLogType.Account,
                isSuspended ? SupervisionLogLevel.Warning : SupervisionLogLevel.Info,
                isSuspended
                    ? $"Compte « {user.Username} » suspendu{(user.SuspensionReason is null ? "" : $" : {user.SuspensionReason}")}."
                    : $"Compte « {user.Username} » réactivé.",
                userId: user.Id,
                cancellationToken: cancellationToken);
        }

        return (await supervisionRepository.GetUserOverviewsAsync(user.Email, cancellationToken))
            .First(overview => overview.Id == user.Id);
    }

    //
    //  Methods — SUP-04
    //

    public Task<List<SupervisionLog>> GetLogsAsync(
        SupervisionLogFilter filter,
        CancellationToken cancellationToken = default)
    {
        if (filter.From is DateTime from && filter.To is DateTime to && from > to)
        {
            throw new BadRequestException("La date de début doit précéder la date de fin.");
        }

        return supervisionRepository.GetLogsAsync(
            filter with { Limit = Math.Clamp(filter.Limit, 1, MaxLogs) },
            cancellationToken);
    }

    public Task<int> CleanupLogsAsync(CancellationToken cancellationToken = default)
    {
        return supervisionRepository.DeleteLogsOlderThanAsync(
            timeProvider.GetUtcNow().UtcDateTime - LogRetention,
            cancellationToken);
    }
}

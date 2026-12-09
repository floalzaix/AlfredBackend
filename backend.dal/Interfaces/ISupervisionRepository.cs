/**
 * Persistence contract for the platform administration (SUP-02 to
 * SUP-04): read-only household overviews, account status and the
 * supervision logs.
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.DAL.Interfaces;

//
//  Interface
//

public interface ISupervisionRepository
{
    // SUP-02: every household, optionally filtered by name.
    Task<List<HouseholdOverview>> GetHouseholdOverviewsAsync(
        string? search,
        CancellationToken cancellationToken = default);

    Task<HouseholdOverview?> GetHouseholdOverviewAsync(
        Guid householdId,
        CancellationToken cancellationToken = default);

    Task<List<HouseholdMemberOverview>> GetHouseholdMembersAsync(
        Guid householdId,
        CancellationToken cancellationToken = default);

    // SUP-03: accounts, optionally filtered by username / email.
    Task<List<UserOverview>> GetUserOverviewsAsync(
        string? search,
        CancellationToken cancellationToken = default);

    Task<User?> GetUserAsync(Guid userId, CancellationToken cancellationToken = default);

    // Saves the suspension fields and, when suspending, revokes every
    // token of the account in the same transaction.
    Task SetSuspensionAsync(
        User user,
        CancellationToken cancellationToken = default);

    // SUP-04
    Task AddLogAsync(SupervisionLog log, CancellationToken cancellationToken = default);

    Task<List<SupervisionLog>> GetLogsAsync(
        SupervisionLogFilter filter,
        CancellationToken cancellationToken = default);

    Task<int> DeleteLogsOlderThanAsync(DateTime limit, CancellationToken cancellationToken = default);
}

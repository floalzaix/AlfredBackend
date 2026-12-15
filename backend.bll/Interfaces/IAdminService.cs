/**
 * Platform administration (superadmin = global User.Role "Admin").
 *
 * Only reachable through the API "Admin" policy, like SUP-01. Being a
 * platform admin gives no right inside a household: controlling a
 * device still requires a membership (SUP-02 is read-only).
 */

//
//  Imports
//

using Backend.Models;

namespace Backend.BLL.Interfaces;

//
//  Interface
//

public interface IAdminService
{
    // SUP-02 (read-only)
    Task<List<HouseholdOverview>> GetHouseholdsAsync(
        string? search, CancellationToken cancellationToken = default);

    Task<HouseholdMaintenanceView> GetHouseholdAsync(
        Guid householdId, CancellationToken cancellationToken = default);

    // SUP-03
    Task<List<UserOverview>> GetUsersAsync(
        string? search, CancellationToken cancellationToken = default);

    Task<UserOverview> SetSuspensionAsync(
        Guid adminId, Guid userId, bool isSuspended, string? reason,
        CancellationToken cancellationToken = default);

    // SUP-04
    Task<List<SupervisionLog>> GetLogsAsync(
        SupervisionLogFilter filter, CancellationToken cancellationToken = default);

    // Removes logs older than the retention period; returns the count.
    Task<int> CleanupLogsAsync(CancellationToken cancellationToken = default);
}

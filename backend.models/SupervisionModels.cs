/**
 * Supervision models (SUP-02 to SUP-04, platform administration).
 *
 * - SupervisionLog: an event worth diagnosing (SUP-04), filterable by
 *   date, type and level. Written by the BLL, never by the clients.
 * - Read models for the maintenance views (SUP-02) and the accounts
 *   list (SUP-03).
 */

//
//  Imports
//

namespace Backend.Models;

//
//  Enums
//

public enum SupervisionLogType
{
    Security,
    Account,
    Device,
    Routine,
    System
}

public enum SupervisionLogLevel
{
    Info,
    Warning,
    Error
}

//
//  Entities
//

public class SupervisionLog
{
    // Snapshot the actor name: later renames/deletions must not rewrite history.
    public string? Username { get; set; }
    public Guid Id { get; set; }

    public DateTime OccurredAt { get; set; }

    public SupervisionLogType Type { get; set; }

    public SupervisionLogLevel Level { get; set; }

    public string Message { get; set; } = string.Empty;

    // Optional context, kept as ids (no foreign keys: a log outlives
    // the user or household it mentions).
    public Guid? UserId { get; set; }

    public Guid? HouseholdId { get; set; }
}

//
//  Read models
//

// SUP-02: one household in the maintenance list.
public record HouseholdOverview(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    int MemberCount,
    IReadOnlyList<string> AdminUsernames,
    int DeviceCount);

public record HouseholdMemberOverview(Guid UserId, string Username, string Email, HouseholdRole Role);

// SUP-02: one household with its members and devices (live state).
public record HouseholdMaintenanceView(
    HouseholdOverview Household,
    IReadOnlyList<HouseholdMemberOverview> Members,
    IReadOnlyList<DeviceWithState> Devices);

// SUP-03: one account in the accounts list.
public record UserOverview(
    Guid Id,
    string Username,
    string Email,
    string Role,
    bool IsSuspended,
    DateTime? SuspendedAt,
    string? SuspensionReason,
    int HouseholdCount);

public record SupervisionLogFilter(
    DateTime? From,
    DateTime? To,
    SupervisionLogType? Type,
    SupervisionLogLevel? Level,
    int Limit);

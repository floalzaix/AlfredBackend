/**
 * DTOs for the platform administration routes (SUP-02 to SUP-04).
 */

//
//  Imports
//

using System.ComponentModel.DataAnnotations;

namespace Backend.API.DTOs;

//
//  Requests
//

/**
 * Body of PATCH /admin/users/{userId}/status (SUP-03).
 */
public sealed class SetUserStatusRequestDTO
{
    [Required(ErrorMessage = "Le statut de suspension est requis !")]
    public bool? IsSuspended { get; set; }

    [MaxLength(500, ErrorMessage = "Le motif ne doit pas dépasser 500 caractères !")]
    public string? Reason { get; set; }
}

//
//  Responses
//

// SUP-02
public sealed record AdminHouseholdResponseDTO(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    int MemberCount,
    IReadOnlyList<string> AdminUsernames,
    int DeviceCount);

public sealed record AdminHouseholdMemberResponseDTO(
    Guid UserId,
    string Username,
    string Email,
    string Role);

public sealed record AdminHouseholdDetailResponseDTO(
    AdminHouseholdResponseDTO Household,
    IReadOnlyList<AdminHouseholdMemberResponseDTO> Members,
    IReadOnlyList<DeviceResponseDTO> Devices,
    int OnlineCount,
    int OfflineCount);

// SUP-03
public sealed record AdminUserResponseDTO(
    Guid Id,
    string Username,
    string Email,
    string Role,
    bool IsSuspended,
    DateTime? SuspendedAt,
    string? SuspensionReason,
    int HouseholdCount);

// SUP-04
public sealed record SupervisionLogResponseDTO(
    Guid Id,
    DateTime OccurredAt,
    string Type,
    string Level,
    string Message,
    Guid? UserId,
    Guid? HouseholdId);

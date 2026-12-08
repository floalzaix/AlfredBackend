/**
 * DTOs for the device routes (APP stories).
 *
 * Enums (type, protocol, status) are sent as strings.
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
 * Body of POST /households/{householdId}/devices (APP-02).
 */
public sealed class ConnectDeviceRequestDTO
{
    [Required(ErrorMessage = "L'appareil du catalogue est requis !")]
    public Guid? CompatibleDeviceId { get; set; }

    [Required(ErrorMessage = "Le nom de l'appareil est requis !")]
    [MaxLength(100, ErrorMessage = "Le nom de l'appareil ne doit pas dépasser 100 caractères !")]
    [RegularExpression(@".*\S.*", ErrorMessage = "Le nom de l'appareil est requis !")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "La description ne doit pas dépasser 500 caractères !")]
    public string? Description { get; set; }

    // Optional room of the same household.
    public Guid? RoomId { get; set; }
}

/**
 * Body of PUT /households/{householdId}/devices/{deviceId} (APP-05).
 *
 * Full replacement: a null roomId takes the device out of its room.
 */
public sealed class UpdateDeviceRequestDTO
{
    [Required(ErrorMessage = "Le nom de l'appareil est requis !")]
    [MaxLength(100, ErrorMessage = "Le nom de l'appareil ne doit pas dépasser 100 caractères !")]
    [RegularExpression(@".*\S.*", ErrorMessage = "Le nom de l'appareil est requis !")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "La description ne doit pas dépasser 500 caractères !")]
    public string? Description { get; set; }

    public Guid? RoomId { get; set; }
}

/**
 * Body of PUT /households/{householdId}/devices/{deviceId}/room
 * (PIE-03 / PIE-06). A null roomId takes the device out of its room.
 */
public sealed class MoveDeviceRequestDTO
{
    public Guid? RoomId { get; set; }
}

//
//  Responses
//

/**
 * Item of GET /devices/catalog (APP-01).
 */
public sealed record CompatibleDeviceResponseDTO(
    Guid Id,
    string Name,
    string Manufacturer,
    string Type,
    string Protocol);

public sealed record DeviceReadingResponseDTO(
    string Key,
    string Value,
    string? Unit);

/**
 * A device of the household with its live state (APP-03).
 */
public sealed record DeviceResponseDTO(
    Guid Id,
    Guid HouseholdId,
    string Name,
    string? Description,
    Guid? RoomId,
    string? RoomName,
    CompatibleDeviceResponseDTO Model,
    string Status,
    IReadOnlyList<DeviceReadingResponseDTO> Readings);

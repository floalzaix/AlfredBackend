/**
 * DTOs for the device routes (APP stories).
 *
 * Enums (type, protocol, status) are sent as strings.
 */

//
//  Imports
//

using Backend.Models;

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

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

/**
 * Body of POST /households/{householdId}/devices/{deviceId}/commands
 * (CTL-01 to CTL-03). Only the values to change are sent.
 */
public sealed class DeviceCommandRequestDTO
{
    // CTL-01
    public bool? Power { get; set; }

    // CTL-02
    [Range(0, 100, ErrorMessage = "La luminosité doit être comprise entre 0 et 100 % !")]
    public int? Brightness { get; set; }

    [RegularExpression(
        "^#[0-9A-Fa-f]{6}$",
        ErrorMessage = "La couleur doit être au format #RRGGBB !")]
    public string? Color { get; set; }

    // CTL-03: 0 = closed, 100 = open.
    [Range(0, 100, ErrorMessage = "La position du volet doit être comprise entre 0 et 100 % !")]
    public int? Position { get; set; }

    // EVO-03: "Start" (with Program), "Pause", "Resume" or "Stop".
    public string? Cycle { get; set; }

    [MaxLength(64, ErrorMessage = "Le programme ne doit pas dépasser 64 caractères !")]
    public string? Program { get; set; }

    // EVO-03: fridge target temperature (°C); the exact range is checked
    // against the appliance.
    [Range(-30, 30, ErrorMessage = "La température demandée est invalide !")]
    public double? Target { get; set; }
}

//
//  Responses
//

/**
 * Item of GET /devices/catalog (APP-01).
 */
// EVO-03: a program offered by a washing machine / dishwasher.
public sealed record ApplianceProgramResponseDTO(string Name, int Minutes);

public sealed record CompatibleDeviceResponseDTO(
    Guid Id,
    string Name,
    string Manufacturer,
    string Type,
    string Protocol,
    bool SupportsColor,
    IReadOnlyList<ApplianceProgramResponseDTO> Programs);

public sealed record DeviceReadingResponseDTO(
    string Key,
    string Value,
    string? Unit,
    DateTime? MeasuredAt);

public sealed class SensorHistoryRequestDTO
{
    [RegularExpression("^(24h|7d)$", ErrorMessage = "Choisissez une période de 24 h ou de 7 jours.")]
    public string? Period { get; set; }
}

public sealed record SensorHistoryResponseDTO(string Period, DateTime From, DateTime To,
    IReadOnlyList<DeviceReadingResponseDTO> Readings);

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

/**
 * SUP-01: catalog metadata, independent of household device instances.
 * New entries are active; status changes use the separate PATCH request.
 */
public sealed class SaveCatalogEntryRequestDTO
{
    [Required(ErrorMessage = "Le nom de l'appareil est requis.")]
    [MaxLength(100, ErrorMessage = "Le nom ne doit pas dépasser 100 caractères.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le fabricant est requis.")]
    [MaxLength(100, ErrorMessage = "Le fabricant ne doit pas dépasser 100 caractères.")]
    public string Manufacturer { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le type est requis.")]
    [EnumDataType(typeof(DeviceType), ErrorMessage = "Le type d'appareil est invalide.")]
    [JsonConverter(typeof(JsonStringEnumConverter<DeviceType>))]
    public DeviceType? Type { get; set; }

    [Required(ErrorMessage = "Le protocole est requis.")]
    [EnumDataType(typeof(DeviceProtocol), ErrorMessage = "Le protocole est invalide.")]
    [JsonConverter(typeof(JsonStringEnumConverter<DeviceProtocol>))]
    public DeviceProtocol? Protocol { get; set; }

    // CTL-02: color lights; ignored for other types. Optional (false).
    public bool SupportsColor { get; set; }
}

public sealed class SetCatalogEntryStatusRequestDTO
{
    [Required(ErrorMessage = "Le statut actif est requis.")]
    public bool? IsActive { get; set; }
}

public sealed record ManagedCatalogEntryResponseDTO(
    Guid Id,
    string Name,
    string Manufacturer,
    string Type,
    string Protocol,
    bool SupportsColor,
    bool IsActive);

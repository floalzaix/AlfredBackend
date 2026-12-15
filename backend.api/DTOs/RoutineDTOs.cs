/**
 * DTOs for the routine routes (ROU stories).
 *
 * Enums and times travel as text ("Schedule", "Above", "07:30",
 * "Monday"); the controller parses them and answers 400 when invalid.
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
 * "When": Manual | Schedule (time + days, empty = every day) |
 * SensorThreshold (device + reading key + Above/Below + value).
 */
public sealed class RoutineTriggerDTO
{
    [Required(ErrorMessage = "Le type de déclencheur est requis !")]
    public string Type { get; set; } = string.Empty;

    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "L'heure doit être au format HH:mm !")]
    public string? Time { get; set; }

    public List<string> Days { get; set; } = [];

    public Guid? DeviceId { get; set; }

    [MaxLength(32, ErrorMessage = "La mesure ne doit pas dépasser 32 caractères !")]
    public string? ReadingKey { get; set; }

    public string? Operator { get; set; }

    public double? Value { get; set; }
}

/**
 * "If" (ROU-09): DeviceValue (device + reading key + Above/Below/Equals
 * + value) or TimeWindow (from / to, HH:mm, may wrap over midnight).
 */
public sealed class RoutineConditionDTO
{
    [Required(ErrorMessage = "Le type de condition est requis !")]
    public string Type { get; set; } = string.Empty;

    public Guid? DeviceId { get; set; }

    [MaxLength(32, ErrorMessage = "La mesure ne doit pas dépasser 32 caractères !")]
    public string? ReadingKey { get; set; }

    public string? Operator { get; set; }

    [MaxLength(64, ErrorMessage = "La valeur ne doit pas dépasser 64 caractères !")]
    public string? Value { get; set; }

    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "L'heure doit être au format HH:mm !")]
    public string? From { get; set; }

    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "L'heure doit être au format HH:mm !")]
    public string? To { get; set; }
}

/**
 * "Then": a device and its target values (same bounds as CTL).
 */
public sealed class RoutineActionDTO
{
    [Required(ErrorMessage = "L'appareil de l'action est requis !")]
    public Guid? DeviceId { get; set; }

    public bool? Power { get; set; }

    [Range(0, 100, ErrorMessage = "La luminosité doit être comprise entre 0 et 100 % !")]
    public int? Brightness { get; set; }

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "La couleur doit être au format #RRGGBB !")]
    public string? Color { get; set; }

    [Range(0, 100, ErrorMessage = "La position du volet doit être comprise entre 0 et 100 % !")]
    public int? Position { get; set; }

    // EVO-03: "Start" (with Program), "Pause", "Resume", "Stop".
    public string? Cycle { get; set; }

    [MaxLength(64, ErrorMessage = "Le programme ne doit pas dépasser 64 caractères !")]
    public string? Program { get; set; }

    [Range(-30, 30, ErrorMessage = "La température demandée est invalide !")]
    public double? Target { get; set; }
}

/**
 * Body of POST (ROU-01) and PUT (ROU-05) /households/{id}/routines.
 */
public sealed class SaveRoutineRequestDTO
{
    [Required(ErrorMessage = "Le nom de la routine est requis !")]
    [MaxLength(100, ErrorMessage = "Le nom de la routine ne doit pas dépasser 100 caractères !")]
    [RegularExpression(@".*\S.*", ErrorMessage = "Le nom de la routine est requis !")]
    public string Name { get; set; } = string.Empty;

    public bool IsEnabled { get; set; } = true;

    [Required(ErrorMessage = "Le déclencheur est requis !")]
    public RoutineTriggerDTO? Trigger { get; set; }

    public List<RoutineConditionDTO> Conditions { get; set; } = [];

    [Required(ErrorMessage = "Une routine doit contenir au moins une action !")]
    [MinLength(1, ErrorMessage = "Une routine doit contenir au moins une action !")]
    public List<RoutineActionDTO> Actions { get; set; } = [];
}

/**
 * Body of PATCH /households/{id}/routines/{routineId}/status (ROU-06).
 */
public sealed class SetRoutineStatusRequestDTO
{
    [Required(ErrorMessage = "Le statut actif est requis !")]
    public bool? IsEnabled { get; set; }
}

//
//  Responses
//

public sealed record RoutineTriggerResponseDTO(
    string Type,
    string? Time,
    IReadOnlyList<string> Days,
    Guid? DeviceId,
    string? DeviceName,
    string? ReadingKey,
    string? Operator,
    double? Value);

public sealed record RoutineConditionResponseDTO(
    string Type,
    Guid? DeviceId,
    string? DeviceName,
    string? ReadingKey,
    string? Operator,
    string? Value,
    string? From,
    string? To);

public sealed record RoutineActionResponseDTO(
    Guid DeviceId,
    string? DeviceName,
    bool? Power,
    int? Brightness,
    string? Color,
    int? Position,
    string? Cycle,
    string? Program,
    double? Target);

public sealed record RoutineActionResultResponseDTO(
    string DeviceName,
    bool Success,
    string Message);

// ROU-03 result and ROU-08 history entry.
public sealed record RoutineRunResponseDTO(
    Guid Id,
    DateTime StartedAt,
    string Origin,
    string Status,
    string? Message,
    IReadOnlyList<RoutineActionResultResponseDTO> Results);

// ROU-02: trigger + number of actions (+ last run).
public sealed record RoutineResponseDTO(
    Guid Id,
    Guid HouseholdId,
    string Name,
    bool IsEnabled,
    RoutineTriggerResponseDTO Trigger,
    IReadOnlyList<RoutineConditionResponseDTO> Conditions,
    IReadOnlyList<RoutineActionResponseDTO> Actions,
    int ActionCount,
    RoutineRunResponseDTO? LastRun,
    DateTime CreatedAt);

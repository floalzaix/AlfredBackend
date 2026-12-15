/**
 * DTOs for the scene routes (ROU-10).
 *
 * Enums travel as text ("Grid", "Gradient", "Diagonal"); the
 * controller parses them and answers 400 when invalid.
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
 * Body of POST / PUT /households/{id}/scenes and of POST .../preview.
 * deviceIds gives the lights in order (strip order, or row by row).
 */
public sealed class SaveSceneRequestDTO
{
    [Required(ErrorMessage = "Le nom de la scène est requis !")]
    [MaxLength(100, ErrorMessage = "Le nom de la scène ne doit pas dépasser 100 caractères !")]
    [RegularExpression(@".*\S.*", ErrorMessage = "Le nom de la scène est requis !")]
    public string Name { get; set; } = string.Empty;

    // "Line" (1D) or "Grid" (2D).
    [Required(ErrorMessage = "La disposition est requise !")]
    public string Layout { get; set; } = "Line";

    // Grid only.
    [Range(1, 16, ErrorMessage = "Une grille a entre 1 et 16 colonnes !")]
    public int Columns { get; set; } = 1;

    // "Solid", "Gradient", "Alternate" or "Radial" (grid only).
    [Required(ErrorMessage = "L'effet est requis !")]
    public string Effect { get; set; } = "Solid";

    // Grid gradient: "Horizontal", "Vertical" or "Diagonal".
    public string Direction { get; set; } = "Horizontal";

    [Required(ErrorMessage = "La couleur principale est requise !")]
    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "La couleur doit être au format #RRGGBB !")]
    public string PrimaryColor { get; set; } = "#FFFFFF";

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "La couleur doit être au format #RRGGBB !")]
    public string? SecondaryColor { get; set; }

    [Range(0, 100, ErrorMessage = "La luminosité doit être comprise entre 0 et 100 % !")]
    public int Brightness { get; set; } = 80;

    [Required(ErrorMessage = "Les lumières de la scène sont requises !")]
    [MinLength(2, ErrorMessage = "Une scène synchronise au moins 2 lumières !")]
    [MaxLength(64, ErrorMessage = "Une scène synchronise au plus 64 lumières !")]
    public List<Guid> DeviceIds { get; set; } = [];
}

//
//  Responses
//

public sealed record SceneCellResponseDTO(
    Guid DeviceId,
    string DeviceName,
    int Position,
    int Row,
    int Column,
    string Color,
    bool? Power,
    int? Brightness);

public sealed record SceneResponseDTO(
    Guid Id,
    Guid HouseholdId,
    string Name,
    string Layout,
    int Columns,
    string Effect,
    string Direction,
    string PrimaryColor,
    string SecondaryColor,
    int Brightness,
    IReadOnlyList<SceneCellResponseDTO> Cells,
    DateTime CreatedAt);

public sealed record SceneCellResultResponseDTO(
    Guid DeviceId,
    string DeviceName,
    int Position,
    bool Success,
    string Message);

public sealed record SceneApplyResponseDTO(
    Guid SceneId,
    DateTime AppliedAt,
    IReadOnlyList<SceneCellResultResponseDTO> Results);

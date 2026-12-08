/**
 * Scene models (ROU-10).
 *
 * A scene arranges several lights of a household in 1D (a strip, in
 * order) or 2D (a grid of N columns) and gives each position a color
 * from a pattern (solid, gradient, alternate / checkerboard, radial).
 * Applying it changes every light at once (coordinated).
 */

//
//  Imports
//

namespace Backend.Models;

//
//  Enums
//

public enum SceneLayout
{
    Line,
    Grid
}

public enum SceneEffect
{
    Solid,
    Gradient,
    Alternate,
    Radial
}

public enum SceneDirection
{
    Horizontal,
    Vertical,
    Diagonal
}

//
//  Entities
//

public class Scene
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public string Name { get; set; } = string.Empty;

    public SceneLayout Layout { get; set; }

    // Grid only: number of columns (rows follow from the light count).
    public int Columns { get; set; }

    public SceneEffect Effect { get; set; }

    // Grid gradient only.
    public SceneDirection Direction { get; set; }

    // "#RRGGBB"; the second color is used by gradient / alternate / radial.
    public string PrimaryColor { get; set; } = "#FFFFFF";

    public string SecondaryColor { get; set; } = "#FFFFFF";

    // 0-100; 0 turns the lights off.
    public int Brightness { get; set; }

    public DateTime CreatedAt { get; set; }

    public List<SceneDevice> Devices { get; set; } = [];
}

// A light and its position in the strip / grid (row-major).
public class SceneDevice
{
    public Guid Id { get; set; }

    public Guid SceneId { get; set; }

    // Deleting the light removes it from the scene (APP-06).
    public Guid DeviceId { get; set; }

    public int Position { get; set; }
}

//
//  Read models
//

/**
 * What one light receives: its place in the layout, the pattern
 * color and the command actually sent (white lights only get a
 * brightness following the color's lightness).
 */
public record SceneCell(
    Guid DeviceId,
    string DeviceName,
    int Position,
    int Row,
    int Column,
    string Color,
    DeviceCommand Command);

public record SceneView(Scene Scene, IReadOnlyList<SceneCell> Cells);

public record SceneCellResult(SceneCell Cell, bool Success, string Message);

public record SceneApplyResult(Guid SceneId, DateTime AppliedAt, IReadOnlyList<SceneCellResult> Results);

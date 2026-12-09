/**
 * Pure computation of a scene (ROU-10): which color and command each
 * light gets from its position. No I/O, so the preview and the real
 * application always match, and it is easy to unit test.
 *
 * Positions are row-major: in a grid of C columns, light i is at
 * row i / C, column i % C. A line is a single row.
 */

//
//  Imports
//

using Backend.Models;

using System.Globalization;

namespace Backend.BLL.Services;

//
//  Class
//

public static class ScenePattern
{
    //
    //  Methods
    //

    public static IReadOnlyList<SceneCell> Compute(Scene scene, IReadOnlyList<DeviceDetails> lights)
    {
        int count = lights.Count;
        int columns = scene.Layout == SceneLayout.Grid ? Math.Clamp(scene.Columns, 1, Math.Max(count, 1)) : count;
        int rows = columns == 0 ? 0 : (count + columns - 1) / columns;

        (int R, int G, int B) first = ParseColor(scene.PrimaryColor);
        (int R, int G, int B) second = ParseColor(scene.SecondaryColor);

        var cells = new List<SceneCell>(count);
        for (int position = 0; position < count; position++)
        {
            int row = position / Math.Max(columns, 1);
            int column = position % Math.Max(columns, 1);

            (int R, int G, int B) rgb = scene.Effect switch
            {
                SceneEffect.Solid => first,
                SceneEffect.Alternate => (row + column) % 2 == 0 ? first : second,
                SceneEffect.Radial => Mix(first, second, RadialRatio(row, column, rows, columns)),
                _ => Mix(first, second, GradientRatio(scene, row, column, rows, columns))
            };

            DeviceDetails light = lights[position];
            cells.Add(new SceneCell(
                light.Device.Id,
                light.Device.Name,
                position,
                row,
                column,
                ToHex(rgb),
                CommandFor(light.Model, rgb, scene.Brightness)));
        }

        return cells;
    }

    //
    //  Helpers
    //

    // 0 at the start, 1 at the end of the strip / grid direction.
    private static double GradientRatio(Scene scene, int row, int column, int rows, int columns)
    {
        double x = columns > 1 ? column / (double)(columns - 1) : 0;
        double y = rows > 1 ? row / (double)(rows - 1) : 0;

        if (scene.Layout == SceneLayout.Line)
        {
            return x;
        }

        return scene.Direction switch
        {
            SceneDirection.Vertical => y,
            SceneDirection.Diagonal => rows > 1 && columns > 1 ? (x + y) / 2 : x + y,
            _ => x
        };
    }

    // 0 at the center, 1 at the farthest corner.
    private static double RadialRatio(int row, int column, int rows, int columns)
    {
        double centerX = (columns - 1) / 2.0;
        double centerY = (rows - 1) / 2.0;
        double max = Math.Sqrt(centerX * centerX + centerY * centerY);

        return max == 0 ? 0 : Math.Sqrt(Math.Pow(column - centerX, 2) + Math.Pow(row - centerY, 2)) / max;
    }

    /**
     * Color lights get the color; white lights get a brightness that
     * follows the color's lightness, so a gradient still shows. A
     * brightness of 0 turns the light off.
     */
    private static DeviceCommand CommandFor(CompatibleDevice model, (int R, int G, int B) rgb, int brightness)
    {
        if (brightness <= 0)
        {
            return new DeviceCommand(Power: false);
        }

        if (model.SupportsColor)
        {
            return new DeviceCommand(Power: true, Brightness: brightness, Color: ToHex(rgb));
        }

        double lightness = (0.2126 * rgb.R + 0.7152 * rgb.G + 0.0722 * rgb.B) / 255;
        int scaled = (int)Math.Round(brightness * Math.Max(lightness, 0.05));
        return new DeviceCommand(Power: true, Brightness: Math.Clamp(scaled, 1, 100));
    }

    private static (int R, int G, int B) Mix((int R, int G, int B) a, (int R, int G, int B) b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return (
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static (int R, int G, int B) ParseColor(string hex)
    {
        int value = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF);
    }

    private static string ToHex((int R, int G, int B) rgb) => $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}";
}

using System.Collections.Concurrent;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>Drawing helpers that work in millimetres.</summary>
internal static class Pen
{
    // Measured large and scaled down, so a line breaks in the same place at every sharpness.
    private const float MeasureSize = 100;

    /// <summary>How far capital letters rise above the line, as a share of the text size.</summary>
    public const double CapHeight = .67;

    private const int MaxRemembered = 5000;

    // Fitting text tries many sizes, and widths only need measuring once.
    private static readonly ConcurrentDictionary<(TextRole, string), double> Widths = new();

    public static double Measure(TextRole role, string text, double size)
    {
        if (!Widths.TryGetValue((role, text), out var width))
        {
            if (Widths.Count >= MaxRemembered)
                Widths.Clear();
            Widths[(role, text)] = width = MeasureLarge(role, text);
        }
        return width * size / MeasureSize;
    }

    private static double MeasureLarge(TextRole role, string text)
    {
        var width = 0.0;
        foreach (var (typeface, run) in CardFonts.Runs(role, text))
        {
            using var font = MakeFont(typeface, MeasureSize);
            width += font.MeasureText(run);
        }
        return width;
    }

    /// <param name="squeeze">Less than 1 makes the letters narrower.</param>
    public static void Text(SKCanvas canvas, TextRole role, string text, double x, double baseline, double size, SKColor colour, double squeeze = 1, (SKColor Colour, double X, double Y)? shadow = null)
    {
        if (shadow is { } under)
            Text(canvas, role, text, x + under.X, baseline + under.Y, size, under.Colour, squeeze);
        using var paint = Fill(colour);
        foreach (var (typeface, run) in CardFonts.Runs(role, text))
        {
            using var font = MakeFont(typeface, (float)size);
            font.ScaleX = (float)squeeze;
            canvas.DrawText(run, (float)x, (float)baseline, SKTextAlign.Left, font, paint);
            x += Measure(role, run, size) * squeeze;
        }
    }

    public static void Shape(SKCanvas canvas, SKPath shape, SKColor fill, SKColor? edge = null, double edgeWidth = .25)
    {
        using var paint = Fill(fill);
        canvas.DrawPath(shape, paint);
        if (edge is not { } colour) return;
        using var line = Line(colour, edgeWidth);
        canvas.DrawPath(shape, line);
    }

    public static SKPaint Fill(SKColor colour) => new() { Color = colour, IsAntialias = true };

    public static SKPaint Line(SKColor colour, double width) =>
        new() { Color = colour, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = (float)width, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };

    /// <summary>A rectangle with its corners cut off at an angle: the shape all our frames are built from.</summary>
    public static SKPath Facet(RectMm area, double corner) => Facet(area, corner, corner, corner, corner);

    public static SKPath Facet(RectMm a, double topLeft, double topRight, double bottomRight, double bottomLeft) => Polygon(
        (a.X + topLeft, a.Y), (a.Right - topRight, a.Y), (a.Right, a.Y + topRight), (a.Right, a.Bottom - bottomRight),
        (a.Right - bottomRight, a.Bottom), (a.X + bottomLeft, a.Bottom), (a.X, a.Bottom - bottomLeft), (a.X, a.Y + topLeft));

    public static SKPath Polygon(params ReadOnlySpan<(double X, double Y)> points)
    {
        using var path = new SKPathBuilder();
        path.MoveTo((float)points[0].X, (float)points[0].Y);
        foreach (var (x, y) in points[1..])
            path.LineTo((float)x, (float)y);
        path.Close();
        return path.Detach();
    }

    public static SKRect ToSkia(this RectMm r) => new((float)r.X, (float)r.Y, (float)r.Right, (float)r.Bottom);

    public static SKColor Mix(SKColor a, SKColor b, double share) => new(
        (byte)Math.Round(a.Red + (b.Red - a.Red) * share), (byte)Math.Round(a.Green + (b.Green - a.Green) * share),
        (byte)Math.Round(a.Blue + (b.Blue - a.Blue) * share), a.Alpha);

    private static SKFont MakeFont(SKTypeface typeface, float size) =>
        new(typeface, size) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias };
}

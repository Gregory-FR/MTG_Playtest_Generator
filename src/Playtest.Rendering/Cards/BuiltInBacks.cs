using Playtest.Core.Layout;
using Playtest.Core.Projects;
using SkiaSharp;

namespace Playtest.Rendering.Cards;

/// <summary>
/// Card backs drawn in code, all our own designs. The patterned ones look the same upside down,
/// so a turned card doesn't give itself away. The outer 4 mm is one colour, so a slightly off-centre cut hardly shows.
/// Units are millimetres from the card's cut corner.
/// </summary>
internal static class BuiltInBacks
{
    private const float Inset = 4;

    /// <summary>Returns false if there is no such back.</summary>
    public static bool TryDraw(SKCanvas canvas, ArtRef art, CardFormat card)
    {
        if (!CardBacks.IsBuiltIn(art))
            return false;
        if (art.Key == CardBacks.Facets.Key) DrawFacets(canvas, card);
        else if (art.Key == CardBacks.Waves.Key) DrawWaves(canvas, card);
        else if (art.Key == CardBacks.Star.Key) DrawStar(canvas, card);
        else DrawPlain(canvas, card);
        return true;
    }

    private static void DrawPlain(SKCanvas canvas, CardFormat card) =>
        DrawPanel(canvas, card, new(0x0F, 0x11, 0x13), new(0x24, 0x31, 0x3F), new(0xA3, 0xAB, 0xB5), _ =>
        {
            using var stripe = new SKPaint { Color = new SKColor(0x2B, 0x3A, 0x4C), StrokeWidth = 2.5f, IsAntialias = true };
            for (var x = -(float)card.HeightMm; x < card.WidthMm; x += 7)
                canvas.DrawLine(x, (float)card.HeightMm, x + (float)card.HeightMm, 0, stripe);
        });

    /// <summary>Rows of cut-gem diamonds in teal.</summary>
    private static void DrawFacets(SKCanvas canvas, CardFormat card) =>
        DrawPanel(canvas, card, new(0x0B, 0x1F, 0x24), new(0x12, 0x3A, 0x42), new(0x8F, 0xC9, 0xC4), panel =>
        {
            var (w, h) = (panel.Width / 5, panel.Height / 5);
            for (var row = -1; row <= 10; row++)
            {
                for (var column = 0; column <= 5; column++)
                {
                    var x = panel.Left + (column + (row % 2 == 0 ? .5f : 0)) * w;
                    var y = panel.Top + (row + 1) * h / 2;
                    DrawGem(canvas, x, y, w / 2, h / 2);
                }
            }
        });

    // Opposite quarters share a colour, which keeps the pattern the same upside down.
    private static void DrawGem(SKCanvas canvas, float x, float y, float w, float h)
    {
        var (light, dark, core) = (new SKColor(0x2C, 0x76, 0x7C), new SKColor(0x1A, 0x50, 0x59), new SKColor(0x3E, 0x92, 0x93));
        Fill(canvas, light, new(x, y), new(x, y - h), new(x + w, y));
        Fill(canvas, light, new(x, y), new(x, y + h), new(x - w, y));
        Fill(canvas, dark, new(x, y), new(x + w, y), new(x, y + h));
        Fill(canvas, dark, new(x, y), new(x - w, y), new(x, y - h));
        Fill(canvas, core, new(x, y - h * .38f), new(x + w * .38f, y), new(x, y + h * .38f), new(x - w * .38f, y));
        using var edge = new SKPaint { Color = new SKColor(0x0F, 0x30, 0x37), Style = SKPaintStyle.Stroke, StrokeWidth = .35f, IsAntialias = true };
        using var outline = Shape(new(x, y - h), new(x + w, y), new(x, y + h), new(x - w, y));
        canvas.DrawPath(outline, edge);
    }

    /// <summary>Flowing plum and rose lines.</summary>
    private static void DrawWaves(SKCanvas canvas, CardFormat card) =>
        DrawPanel(canvas, card, new(0x1E, 0x12, 0x25), new(0x33, 0x1D, 0x3D), new(0xD9, 0xA9, 0xBC), panel =>
        {
            const int lines = 25; // odd, so one runs through the middle
            var step = panel.Height / (lines - 5);
            for (var i = 0; i < lines; i++)
            {
                var fromMiddle = i - lines / 2;
                var strength = 1 - Math.Abs(fromMiddle) / (lines / 2f);
                using var line = new SKPathBuilder();
                line.MoveTo(panel.Left - 1, Height(panel.Left - 1));
                for (var x = panel.Left - .5f; x <= panel.Right + 1; x += .5f)
                    line.LineTo(x, Height(x));
                using var path = line.Detach();
                using var paint = new SKPaint
                {
                    Color = Blend(new SKColor(0x5B, 0x31, 0x62), new SKColor(0xC9, 0x7C, 0x97), strength),
                    Style = SKPaintStyle.Stroke, StrokeWidth = .7f + 1.3f * strength, IsAntialias = true,
                };
                canvas.DrawPath(path, paint);

                // A sine wave through the exact centre is unchanged by a half turn.
                float Height(float x) =>
                    panel.MidY + fromMiddle * step + 7 * MathF.Sin((x - panel.MidX) / panel.Width * 2 * MathF.PI);
            }
        });

    /// <summary>One eight-pointed silver star on slate blue, with fine rays.</summary>
    private static void DrawStar(SKCanvas canvas, CardFormat card) =>
        DrawPanel(canvas, card, new(0x10, 0x17, 0x2B), new(0x1B, 0x27, 0x47), new(0xB9, 0xC4, 0xD9), panel =>
        {
            var middle = new SKPoint(panel.MidX, panel.MidY);
            using var ray = new SKPaint { Color = new SKColor(0x2B, 0x3B, 0x66), StrokeWidth = .5f, IsAntialias = true };
            for (var i = 0; i < 48; i++)
                canvas.DrawLine(middle, Around(middle, 60, i * 360f / 48), ray);

            using var square = new SKPaint { Color = new SKColor(0x5B, 0x6F, 0x9E), Style = SKPaintStyle.Stroke, StrokeWidth = .5f, IsAntialias = true };
            using var lozenge = Shape(new(middle.X, panel.Top + 4), new(panel.Right - 4, middle.Y), new(middle.X, panel.Bottom - 4), new(panel.Left + 4, middle.Y));
            canvas.DrawPath(lozenge, square);

            DrawPoints(canvas, middle, 14, 45);
            DrawPoints(canvas, middle, 21, 0);
        });

    // Each point is split into a light and a dark half, like a folded paper star.
    private static void DrawPoints(SKCanvas canvas, SKPoint middle, float length, float turn)
    {
        for (var i = 0; i < 4; i++)
        {
            var angle = turn + i * 90;
            var tip = Around(middle, length, angle);
            Fill(canvas, new SKColor(0xD5, 0xDD, 0xEC), middle, tip, Around(middle, length * .27f, angle - 45));
            Fill(canvas, new SKColor(0x7F, 0x90, 0xB4), middle, tip, Around(middle, length * .27f, angle + 45));
        }
    }

    private static void DrawPanel(
        SKCanvas canvas, CardFormat card, SKColor border, SKColor ground, SKColor line, Action<SKRect> pattern)
    {
        canvas.Clear(border);
        var panel = new SKRect(Inset, Inset, (float)card.WidthMm - Inset, (float)card.HeightMm - Inset);
        using var fill = new SKPaint { Color = ground, IsAntialias = true };
        canvas.DrawRoundRect(panel, 2, 2, fill);

        canvas.Save();
        using (var clip = new SKRoundRect(panel, 2, 2))
            canvas.ClipRoundRect(clip, antialias: true);
        pattern(panel);
        canvas.Restore();

        using var edge = new SKPaint { Color = line, Style = SKPaintStyle.Stroke, StrokeWidth = .4f, IsAntialias = true };
        canvas.DrawRoundRect(panel, 2, 2, edge);
    }

    private static void Fill(SKCanvas canvas, SKColor colour, params SKPoint[] corners)
    {
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        using var shape = Shape(corners);
        canvas.DrawPath(shape, paint);
    }

    private static SKPath Shape(params SKPoint[] corners)
    {
        using var outline = new SKPathBuilder();
        outline.AddPoly(corners, close: true);
        return outline.Detach();
    }

    private static SKPoint Around(SKPoint middle, float distance, float degrees)
    {
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
        return new(middle.X + sin * distance, middle.Y - cos * distance);
    }

    private static SKColor Blend(SKColor from, SKColor to, float amount) => new(
        (byte)(from.Red + (to.Red - from.Red) * amount),
        (byte)(from.Green + (to.Green - from.Green) * amount),
        (byte)(from.Blue + (to.Blue - from.Blue) * amount));
}

using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>What a themed frame draws with. Everything is in millimetres from the card's cut corner.</summary>
internal sealed class Brush(SKCanvas canvas, FrameLayout layout, FramePalette colours)
{
    public static readonly RectMm Card = new(0, 0, CardFormat.Standard.WidthMm, CardFormat.Standard.HeightMm);
    public static readonly RectMm Bleed = Card.Inflate(ArtGeometry.MpcBleedMm);

    // Not quite black, which would hide a mistake that leaves part of the card unpainted.
    public static readonly SKColor Black = new(0x0C, 0x0C, 0x0E);

    public FrameLayout Layout => layout;
    public FramePalette Colours => colours;
    public SKCanvas Canvas => canvas;

    public static SKPath Round(RectMm a, double corner)
    {
        using var path = new SKPathBuilder();
        path.AddRoundRect(a.ToSkia(), (float)corner, (float)corner);
        return path.Detach();
    }

    /// <summary>A bar whose ends bulge outwards.</summary>
    public static SKPath Bulged(RectMm a, double bulge)
    {
        using var path = new SKPathBuilder();
        path.MoveTo((float)(a.X + bulge), (float)a.Y);
        path.LineTo((float)(a.Right - bulge), (float)a.Y);
        path.QuadTo((float)(a.Right + bulge), (float)a.CentreY, (float)(a.Right - bulge), (float)a.Bottom);
        path.LineTo((float)(a.X + bulge), (float)a.Bottom);
        path.QuadTo((float)(a.X - bulge), (float)a.CentreY, (float)(a.X + bulge), (float)a.Y);
        path.Close();
        return path.Detach();
    }

    public void Fill(RectMm area, SKColor colour)
    {
        using var paint = Pen.Fill(colour);
        canvas.DrawRect(area.ToSkia(), paint);
    }

    public void Box(RectMm area, double corner, SKColor fill, SKColor? edge = null, double width = .3)
    {
        using var shape = Round(area, corner);
        Pen.Shape(canvas, shape, fill, edge, width);
    }

    public void Bar(RectMm area, SKColor fill, SKColor? edge = null, double width = .3, double bulge = 1.6)
    {
        using var shape = Bulged(area, bulge);
        Pen.Shape(canvas, shape, fill, edge, width);
    }

    public void Outline(RectMm area, double corner, SKColor colour, double width)
    {
        using var shape = Round(area, corner);
        using var line = Pen.Line(colour, width);
        canvas.DrawPath(shape, line);
    }

    public void Line(SKColor colour, double width, params ReadOnlySpan<(double X, double Y)> points)
    {
        using var line = Pen.Line(colour, width);
        for (var i = 1; i < points.Length; i++)
            canvas.DrawLine((float)points[i - 1].X, (float)points[i - 1].Y, (float)points[i].X, (float)points[i].Y, line);
    }

    public void Dot(double x, double y, double radius, SKColor colour)
    {
        using var paint = Pen.Fill(colour);
        canvas.DrawCircle((float)x, (float)y, (float)radius, paint);
    }

    public void Ring(double x, double y, double radius, SKColor colour, double width)
    {
        using var line = Pen.Line(colour, width);
        canvas.DrawCircle((float)x, (float)y, (float)radius, line);
    }

    public void Polygon(SKColor fill, SKColor? edge, double width, params ReadOnlySpan<(double, double)> points)
    {
        using var shape = Pen.Polygon(points);
        Pen.Shape(canvas, shape, fill, edge, width);
    }

    /// <summary>The frame colour, going from one to the other across a two-colour card.</summary>
    public void Ground(RectMm area, double corner, Func<SKColor, SKColor>? tone = null, bool deep = false, byte strength = 255)
    {
        tone ??= c => c;
        var (left, right) = deep ? (colours.Deep, colours.Second?.Deep ?? colours.Deep) : (colours.Ground, colours.Second?.Ground ?? colours.Ground);
        using var paint = new SKPaint { IsAntialias = true };
        using var across = SKShader.CreateLinearGradient(new(24, 0), new(39, 0),
            [tone(left).WithAlpha(strength), tone(right).WithAlpha(strength)], SKShaderTileMode.Clamp);
        paint.Shader = across;
        using var shape = Round(area, corner);
        canvas.DrawPath(shape, paint);
    }

    /// <summary>A line in the frame colour, brighter or darker as asked.</summary>
    public void GroundLine(SKPath shape, double width, Func<SKColor, SKColor>? tone = null)
    {
        tone ??= c => c;
        using var line = Pen.Line(colours.Ground, width);
        using var across = SKShader.CreateLinearGradient(new(24, 0), new(39, 0),
            [tone(colours.Ground), tone(colours.Second?.Ground ?? colours.Ground)], SKShaderTileMode.Clamp);
        line.Shader = across;
        canvas.DrawPath(shape, line);
    }

    /// <summary>Shades an area from one colour to another.</summary>
    public void Fade(RectMm area, double corner, (double X, double Y) from, (double X, double Y) to, params SKColor[] shades)
    {
        using var paint = new SKPaint { IsAntialias = true };
        using var fade = SKShader.CreateLinearGradient(new((float)from.X, (float)from.Y), new((float)to.X, (float)to.Y), shades, SKShaderTileMode.Clamp);
        paint.Shader = fade;
        using var shape = Round(area, corner);
        canvas.DrawPath(shape, paint);
    }

    /// <summary>Uneven speckles or streaks, like stone, paper or brushed metal.</summary>
    /// <param name="fineX">How often it changes across, per millimetre. Different numbers give streaks.</param>
    public void Grain(RectMm area, double corner, SKColor colour, double strength, double fineX = .5, double fineY = .5, int seed = 1)
    {
        using var noise = SKShader.CreatePerlinNoiseFractalNoise((float)fineX, (float)fineY, 4, seed);
        // The noise's red decides how much of the one colour shows.
        using var tint = SKColorFilter.CreateColorMatrix([
            0, 0, 0, 0, colour.Red / 255f,
            0, 0, 0, 0, colour.Green / 255f,
            0, 0, 0, 0, colour.Blue / 255f,
            (float)(strength * 4), 0, 0, 0, (float)(-strength * 1.5)]);
        using var paint = new SKPaint { IsAntialias = true, Shader = noise, ColorFilter = tint };
        using var shape = Round(area, corner);
        canvas.DrawPath(shape, paint);
    }

    /// <summary>Light from the top left on a raised edge, or a sunken one the other way round.</summary>
    public void Bevel(RectMm a, double width, bool isRaised, byte strength = 120)
    {
        var (light, dark) = (SKColors.White.WithAlpha(strength), SKColors.Black.WithAlpha(strength));
        var (first, second) = isRaised ? (light, dark) : (dark, light);
        var inner = a.Inflate(-width);
        Polygon(first, null, 0, (a.X, a.Y), (a.Right, a.Y), (inner.Right, inner.Y), (inner.X, inner.Y), (inner.X, inner.Bottom), (a.X, a.Bottom));
        Polygon(second, null, 0, (a.Right, a.Bottom), (a.X, a.Bottom), (inner.X, inner.Bottom), (inner.Right, inner.Bottom), (inner.Right, inner.Y), (a.Right, a.Y));
    }

    public void Glow(SKPath shape, SKColor colour, double width, double spread)
    {
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)spread);
        using (var halo = Pen.Line(colour, width * 2.5))
        {
            halo.MaskFilter = blur;
            canvas.DrawPath(shape, halo);
        }
        using var line = Pen.Line(Pen.Mix(colour, SKColors.White, .55), width);
        canvas.DrawPath(shape, line);
    }

    /// <summary>Draws the same corner ornament in all four corners. It is drawn for the top left, with 0,0 in the corner.</summary>
    public void Corners(RectMm area, Action draw)
    {
        foreach (var (x, y, flipX, flipY) in new[] { (area.X, area.Y, 1, 1), (area.Right, area.Y, -1, 1), (area.X, area.Bottom, 1, -1), (area.Right, area.Bottom, -1, -1) })
        {
            canvas.Save();
            canvas.Translate((float)x, (float)y);
            canvas.Scale(flipX, flipY);
            draw();
            canvas.Restore();
        }
    }

    public void Curve(SKColor colour, double width, (double X, double Y) from, params ReadOnlySpan<(double X1, double Y1, double X2, double Y2, double X, double Y)> bends)
    {
        using var path = new SKPathBuilder();
        path.MoveTo((float)from.X, (float)from.Y);
        foreach (var b in bends)
            path.CubicTo((float)b.X1, (float)b.Y1, (float)b.X2, (float)b.Y2, (float)b.X, (float)b.Y);
        using var shape = path.Detach();
        using var line = Pen.Line(colour, width);
        canvas.DrawPath(shape, line);
    }

    /// <summary>Paints only inside the given area, or only outside it.</summary>
    public void Within(SKPath area, bool inside, Action draw)
    {
        canvas.Save();
        canvas.ClipPath(area, inside ? SKClipOperation.Intersect : SKClipOperation.Difference, true);
        draw();
        canvas.Restore();
    }
}

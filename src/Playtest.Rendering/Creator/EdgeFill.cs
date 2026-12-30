using System.Collections.Concurrent;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

// Fills the gaps beside a picture that doesn't cover its area.
internal sealed class EdgeFill
{
    // Scans and crops often have a stray line of frame at the very edge, so this many of the picture's pixels fade into the filling.
    private const double FadePixels = 6;

    private const int MaxRemembered = 4;
    private readonly ConcurrentDictionary<(string Art, RectMm Picture, RectMm Area), SKImage> _known = new();

    /// <param name="isQuick">Colours and lines only, for while the picture is being moved.</param>
    /// <returns>A picture of the whole area, or null if there is no gap.</returns>
    public SKImage? For(string key, OpenedArt art, RectMm picture, RectMm area, bool isQuick, CancellationToken cancel)
    {
        var fade = FadePixels * picture.Width / art.Width;
        var whole = Shrink(picture, area, fade);
        if (whole == picture) return null;
        if (_known.TryGetValue((key, picture, area), out var ready)) return ready;
        if (isQuick) return GapPainter.Sketch(art, picture, whole, area);

        var painted = GapPainter.Paint(art, picture, whole, area, cancel);
        if (_known.Count >= MaxRemembered)
            _known.Clear(); // a drawing may still be using one, so the garbage collector frees them
        return _known[(key, picture, area)] = painted;
    }

    public static void Draw(SKCanvas canvas, SKImage? filling, OpenedArt art, RectMm picture, RectMm area, SKSamplingOptions sampling)
    {
        if (filling is null)
        {
            canvas.DrawImage(art.Image, picture.ToSkia(), sampling);
            return;
        }
        canvas.DrawImage(filling, area.ToSkia(), CustomCardRenderer.Enlarging);
        canvas.SaveLayer();
        canvas.DrawImage(art.Image, picture.ToSkia(), sampling);
        var whole = Shrink(picture, area, FadePixels * picture.Width / art.Width);
        if (whole.X > picture.X) FadeOut(canvas, new(Mm(picture.X), 0), new(Mm(whole.X), 0));
        if (whole.Y > picture.Y) FadeOut(canvas, new(0, Mm(picture.Y)), new(0, Mm(whole.Y)));
        if (whole.Right < picture.Right) FadeOut(canvas, new(Mm(picture.Right), 0), new(Mm(whole.Right), 0));
        if (whole.Bottom < picture.Bottom) FadeOut(canvas, new(0, Mm(picture.Bottom)), new(0, Mm(whole.Bottom)));
        canvas.Restore();

        static float Mm(double value) => (float)value;
    }

    // Without the pixels that fade, on the sides that have a gap.
    private static RectMm Shrink(RectMm picture, RectMm area, double fade)
    {
        const double hair = .02;
        var (across, down) = (Math.Min(fade, picture.Width / 4), Math.Min(fade, picture.Height / 4));
        var left = picture.X > area.X + hair ? picture.X + across : picture.X;
        var top = picture.Y > area.Y + hair ? picture.Y + down : picture.Y;
        var right = picture.Right < area.Right - hair ? picture.Right - across : picture.Right;
        var bottom = picture.Bottom < area.Bottom - hair ? picture.Bottom - down : picture.Bottom;
        return (left, top, right, bottom) == (picture.X, picture.Y, picture.Right, picture.Bottom) ? picture : new(left, top, right - left, bottom - top);
    }

    private static void FadeOut(SKCanvas canvas, SKPoint clear, SKPoint full)
    {
        using var gradient = SKShader.CreateLinearGradient(clear, full, [SKColors.Transparent, SKColors.Black], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = gradient, BlendMode = SKBlendMode.DstIn };
        canvas.DrawPaint(paint);
    }
}

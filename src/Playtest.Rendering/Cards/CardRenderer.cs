using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using SkiaSharp;

namespace Playtest.Rendering.Cards;

/// <summary>Opens only the library's images, which have passed the safety checks.</summary>
public sealed class CardRenderer(IImageLibrary library) : ICardRenderer
{
    private static readonly SKSamplingOptions Smooth = new(SKCubicResampler.Mitchell);

    public Task<byte[]> RenderAsync(
        ArtRef? art, string name, CardFormat card, double bleedMm, double dpi, CancellationToken cancel = default) =>
        Task.Run(() =>
        {
            var all = card.WithBleed(bleedMm);
            var (width, height) = card.PixelSize(bleedMm, dpi);
            using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque)); // printers have no use for see-through
            using (var canvas = new SKCanvas(bitmap))
            {
                // One unit is now a millimetre, and 0,0 the card's cut corner.
                canvas.Scale((float)(width / all.Width), (float)(height / all.Height));
                canvas.Translate((float)bleedMm, (float)bleedMm);
                Draw(canvas, art, name, card, bleedMm);
            }
            cancel.ThrowIfCancellationRequested();
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }, cancel);

    private void Draw(SKCanvas canvas, ArtRef? art, string name, CardFormat card, double bleedMm)
    {
        var key = art?.BestKey;
        if (key is not null && library.Contains(key))
            DrawArt(canvas, key, card, bleedMm);
        else if (art is null || !BuiltInBacks.TryDraw(canvas, art, card))
            DrawPlaceholder(canvas, name, card);
    }

    private void DrawArt(SKCanvas canvas, string key, CardFormat card, double bleedMm)
    {
        using var stream = library.OpenRead(key);
        using var data = SKData.Create(stream);
        using var original = SKImage.FromEncodedData(data) ?? throw new InvalidDataException("A library image can't be read.");
        using var rounded = HasWhiteCorners(original, card) ? CutCorners(original, card) : null;
        var image = rounded ?? original;

        // Scans have see-through rounded corners. Fill them with the border colour first.
        canvas.Clear(BorderColour(image));

        var artBleed = (float)ArtGeometry.DetectBleedMm(image.Width, image.Height, card);
        var target = new SKRect(-artBleed, -artBleed, (float)card.WidthMm + artBleed, (float)card.HeightMm + artBleed);
        if (!IsCardShaped(image, card))
        {
            // A plain picture: trim what hangs over, rather than squash it.
            var all = card.WithBleed(bleedMm);
            var scale = Math.Max((float)all.Width / image.Width, (float)all.Height / image.Height);
            canvas.DrawImage(image, SKRect.Create(
                ((float)card.WidthMm - image.Width * scale) / 2, ((float)card.HeightMm - image.Height * scale) / 2,
                image.Width * scale, image.Height * scale), Smooth);
        }
        else if (artBleed < bleedMm && !HasPlainBorder(image, card, artBleed))
        {
            // Not enough bleed in the art, so mirror it outwards.
            var toCard = SKMatrix.CreateScale(target.Width / image.Width, target.Height / image.Height)
                .PostConcat(SKMatrix.CreateTranslation(target.Left, target.Top));
            using var mirror = image.ToShader(SKShaderTileMode.Mirror, SKShaderTileMode.Mirror, Smooth, toCard);
            using var paint = new SKPaint { Shader = mirror };
            canvas.DrawPaint(paint);
        }
        else
        {
            canvas.DrawImage(image, target, Smooth);
        }
    }

    // Within a tenth, for bleed and careless cropping.
    private static bool IsCardShaped(SKImage image, CardFormat card) =>
        Math.Abs((double)image.Width / image.Height / (card.WidthMm / card.HeightMm) - 1) < .1;

    // One colour all around, so it can simply carry on past the edge. Mirrored, the frame and small print would come back beyond it.
    private static bool HasPlainBorder(SKImage image, CardFormat card, double artBleed)
    {
        const int steps = 24, near = 26;
        const double depthMm = .8;
        var border = BorderColour(image);
        var depth = (int)(depthMm / (card.WidthMm + 2 * artBleed) * image.Width);
        for (var i = 0; i <= steps; i++)
        {
            // From past one rounded corner to before the next.
            var along = .08 + .84 * i / steps;
            var (x, y) = ((int)(along * image.Width), (int)(along * image.Height));
            if (!IsBorder(x, depth) || !IsBorder(x, image.Height - 1 - depth) || !IsBorder(depth, y) || !IsBorder(image.Width - 1 - depth, y)) return false;
        }
        return true;

        bool IsBorder(int x, int y) => Pixel(image, x, y) is { } c && Math.Max(Math.Abs(c.Red - border.Red), Math.Max(Math.Abs(c.Green - border.Green), Math.Abs(c.Blue - border.Blue))) <= near;
    }

    private static SKColor BorderColour(SKImage image) =>
        Pixel(image, Math.Min(2, image.Width - 1), image.Height / 2)?.WithAlpha(255) ?? SKColors.Black;

    private static SKColor? Pixel(SKImage image, int x, int y)
    {
        var info = new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var target = new SKBitmap(info);
        return image.ReadPixels(info, target.GetPixels(), info.RowBytes, x, y) ? target.GetPixel(0, 0) : null;
    }

    // Some scans have white paper around their rounded corners instead of nothing.
    private static bool HasWhiteCorners(SKImage image, CardFormat card)
    {
        var (right, bottom) = (image.Width - 1, image.Height - 1);
        return IsCardShaped(image, card) && ArtGeometry.DetectBleedMm(image.Width, image.Height, card) == 0 &&
            IsWhite(0, 0) && IsWhite(right, 0) && IsWhite(0, bottom) && IsWhite(right, bottom) &&
            !IsWhite(Math.Min(2, right), image.Height / 2) && !IsWhite(image.Width / 2, bottom - Math.Min(2, bottom));

        bool IsWhite(int x, int y) => Pixel(image, x, y) is { Alpha: 255, Red: > 235, Green: > 235, Blue: > 235 };
    }

    private static SKImage CutCorners(SKImage image, CardFormat card)
    {
        // A little rounder than the card, to take off the blurred edge too.
        var radius = (float)(card.CornerRadiusMm * 1.25 / card.WidthMm * image.Width);
        using var surface = SKSurface.Create(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidDataException("There isn't enough memory to draw this image.");
        using var shape = new SKRoundRect(SKRect.Create(image.Width, image.Height), radius);
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.ClipRoundRect(shape, antialias: true);
        surface.Canvas.DrawImage(image, SKRect.Create(image.Width, image.Height), Smooth);
        return surface.Snapshot();
    }

    private static void DrawPlaceholder(SKCanvas canvas, string name, CardFormat card)
    {
        canvas.Clear(new SKColor(0x24, 0x28, 0x2D));
        using var font = new SKFont(SKTypeface.Default, 5) { Subpixel = true };
        using var ink = new SKPaint { Color = new SKColor(0xEC, 0xEE, 0xF0), IsAntialias = true };
        var width = font.MeasureText(name);
        if (width > card.WidthMm - 10)
            font.Size *= (float)(card.WidthMm - 10) / width;
        canvas.DrawText(name, (float)card.WidthMm / 2, (float)card.HeightMm / 2, SKTextAlign.Center, font, ink);
    }
}

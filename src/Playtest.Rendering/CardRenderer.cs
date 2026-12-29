using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using SkiaSharp;

namespace Playtest.Rendering;

/// <summary>Only ever opens images from the library, which have already passed the safety checks.</summary>
public sealed class CardRenderer(IImageLibrary library) : ICardRenderer
{
    private static readonly SKSamplingOptions Smooth = new(SKCubicResampler.Mitchell);

    public Task<byte[]> RenderAsync(
        ArtRef? art, string name, CardFormat card, double bleedMm, double dpi, CancellationToken cancel = default) =>
        Task.Run(() =>
        {
            var width = ArtGeometry.Pixels(card.WidthMm + 2 * bleedMm, dpi);
            var height = ArtGeometry.Pixels(card.HeightMm + 2 * bleedMm, dpi);
            using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(bitmap))
            {
                // From here on, one unit is a millimetre and 0,0 is the card's cut corner.
                canvas.Scale((float)(width / (card.WidthMm + 2 * bleedMm)), (float)(height / (card.HeightMm + 2 * bleedMm)));
                canvas.Translate((float)bleedMm, (float)bleedMm);
                Draw(canvas, art, name, card, bleedMm);
            }
            cancel.ThrowIfCancellationRequested();
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }, cancel);

    private void Draw(SKCanvas canvas, ArtRef? art, string name, CardFormat card, double bleedMm)
    {
        var key = art?.LibraryKey ?? art?.PreviewKey;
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
            // A plain picture. Fill the card and trim what hangs over, rather than squash it.
            var (fullWidth, fullHeight) = ((float)(card.WidthMm + 2 * bleedMm), (float)(card.HeightMm + 2 * bleedMm));
            var scale = Math.Max(fullWidth / image.Width, fullHeight / image.Height);
            canvas.DrawImage(image, SKRect.Create(
                ((float)card.WidthMm - image.Width * scale) / 2, ((float)card.HeightMm - image.Height * scale) / 2,
                image.Width * scale, image.Height * scale), Smooth);
        }
        else if (artBleed < bleedMm)
        {
            // Not enough bleed in the art, so continue it outwards as a mirror image.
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

    /// <summary>Within a tenth, which allows for bleed and careless cropping.</summary>
    private static bool IsCardShaped(SKImage image, CardFormat card) =>
        Math.Abs((double)image.Width / image.Height / (card.WidthMm / card.HeightMm) - 1) < .1;

    private static SKColor BorderColour(SKImage image) =>
        Pixel(image, Math.Min(2, image.Width - 1), image.Height / 2)?.WithAlpha(255) ?? SKColors.Black;

    private static SKColor? Pixel(SKImage image, int x, int y)
    {
        var info = new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var target = new SKBitmap(info);
        return image.ReadPixels(info, target.GetPixels(), info.RowBytes, x, y) ? target.GetPixel(0, 0) : null;
    }

    /// <summary>Some scans have white paper around their rounded corners instead of nothing.</summary>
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
        // A little rounder than the card, to take off the blurred edge as well.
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

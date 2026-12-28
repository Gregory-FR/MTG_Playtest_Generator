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
        else if (art == ArtRef.PlainBack)
            DrawPlainBack(canvas, card);
        else
            DrawPlaceholder(canvas, name, card);
    }

    private void DrawArt(SKCanvas canvas, string key, CardFormat card, double bleedMm)
    {
        using var stream = library.OpenRead(key);
        using var data = SKData.Create(stream);
        using var image = SKImage.FromEncodedData(data) ?? throw new InvalidDataException("A library image can't be read.");

        // Scans have see-through rounded corners. Fill them with the border colour first.
        canvas.Clear(BorderColour(image));

        var artBleed = (float)ArtGeometry.DetectBleedMm(image.Width, image.Height, card);
        var target = new SKRect(-artBleed, -artBleed, (float)card.WidthMm + artBleed, (float)card.HeightMm + artBleed);
        if (artBleed < bleedMm)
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

    private static SKColor BorderColour(SKImage image)
    {
        var info = new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var target = new SKBitmap(info);
        return image.ReadPixels(info, target.GetPixels(), info.RowBytes, Math.Min(2, image.Width - 1), image.Height / 2)
            ? target.GetPixel(0, 0).WithAlpha(255)
            : SKColors.Black;
    }

    private static void DrawPlainBack(SKCanvas canvas, CardFormat card)
    {
        canvas.Clear(new SKColor(0x0F, 0x11, 0x13));
        var panel = new SKRect(4, 4, (float)card.WidthMm - 4, (float)card.HeightMm - 4);
        using var fill = new SKPaint { Color = new SKColor(0x24, 0x31, 0x3F), IsAntialias = true };
        canvas.DrawRoundRect(panel, 2, 2, fill);

        canvas.Save();
        using (var clip = new SKRoundRect(panel, 2, 2))
            canvas.ClipRoundRect(clip, antialias: true);
        using var stripe = new SKPaint { Color = new SKColor(0x2B, 0x3A, 0x4C), StrokeWidth = 2.5f, IsAntialias = true };
        for (var x = -(float)card.HeightMm; x < card.WidthMm; x += 7)
            canvas.DrawLine(x, (float)card.HeightMm, x + (float)card.HeightMm, 0, stripe);
        canvas.Restore();

        using var line = new SKPaint { Color = new SKColor(0xA3, 0xAB, 0xB5), Style = SKPaintStyle.Stroke, StrokeWidth = .4f, IsAntialias = true };
        canvas.DrawRoundRect(panel, 2, 2, line);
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

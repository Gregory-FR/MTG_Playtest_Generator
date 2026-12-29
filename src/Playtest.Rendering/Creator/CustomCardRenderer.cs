using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

public sealed class CustomCardRenderer(IImageLibrary library, FrameStyles styles, Real.FrameParts? parts = null) : ICustomCardRenderer
{
    internal static readonly SKSamplingOptions Shrinking = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private static readonly SKSamplingOptions Enlarging = new(SKCubicResampler.Mitchell);

    /// <summary>Art looks soft in print below this many dots per inch.</summary>
    public const double SharpEnoughDpi = 250;

    private const double PreviewBelowDpi = 400;
    private readonly ArtCache _art = new(library);

    public IReadOnlyList<FrameStyleInfo> Styles { get; } = [.. styles.All.Select(s => s.Info)];

    public bool Suits(CustomFace face, string style) => styles.Find(style).Suits(face);

    public int? ArtDpi(CustomFace face, int width, int height)
    {
        var area = styles.Find(face.Style).Layout(face, FramePalette.For(face)).Art;
        return (int)Math.Round(width / face.Crop.Place(width, height, area).Width * ArtGeometry.MmPerInch);
    }

    public async Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default)
    {
        if (parts is not null && styles.Find(face.Style).Parts(face) is { Count: > 0 } needed)
            await parts.PrepareAsync(needed, cancel);
        return await Task.Run(() => DrawNow(face, dpi, cancel), cancel);
    }

    private DrawnCard DrawNow(CustomFace face, double dpi, CancellationToken cancel)
    {
        const double bleed = ArtGeometry.MpcBleedMm;
        var card = CardFormat.Standard;
        var width = ArtGeometry.Pixels(card.WidthMm + 2 * bleed, dpi);
        var height = ArtGeometry.Pixels(card.HeightMm + 2 * bleed, dpi);
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        DrawnCard drawn;
        using (var canvas = new SKCanvas(bitmap))
        {
            // From here on, one unit is a millimetre and 0,0 is the card's cut corner.
            canvas.Scale((float)(width / (card.WidthMm + 2 * bleed)), (float)(height / (card.HeightMm + 2 * bleed)));
            canvas.Translate((float)bleed, (float)bleed);
            var art = _art.Open(face.ArtKey, isPreview: dpi < PreviewBelowDpi);
            drawn = Draw(canvas, face, art);
        }
        cancel.ThrowIfCancellationRequested();
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return drawn with { Png = png.ToArray() };
    }

    private DrawnCard Draw(SKCanvas canvas, CustomFace face, OpenedArt? art)
    {
        var style = styles.Find(face.Style);
        var colours = FramePalette.For(face);
        var layout = style.Layout(face, colours);
        var text = FaceText.Prepare(face, ref layout);

        style.DrawBehindArt(canvas, layout, colours);
        var placed = art is null ? null : DrawArt(canvas, face.Crop, art, layout);
        style.DrawOverArt(canvas, layout, colours);
        text.Draw(canvas, colours);

        var warnings = text.Warnings.ToList();
        if (art is null)
            warnings.Add(new(CardPart.Art, face.ArtKey is null ? "This card has no art yet." : "The art is missing from this PC's library. Add it again."));
        else
            warnings.AddRange(CheckArt(art, placed!));
        return new DrawnCard([], text.Regions, warnings) { Art = placed };
    }

    private static PlacedArt DrawArt(SKCanvas canvas, ArtCrop crop, OpenedArt art, FrameLayout layout)
    {
        var picture = crop.Place(art.Width, art.Height, layout.Art);
        canvas.Save();
        using (var clip = Pen.Facet(layout.Art, layout.ArtCorner))
            canvas.ClipPath(clip, SKClipOperation.Intersect, antialias: true);
        var isShrinking = picture.Width * canvas.TotalMatrix.ScaleX < art.Image.Width;
        canvas.DrawImage(art.Image, picture.ToSkia(), isShrinking ? Shrinking : Enlarging);
        canvas.Restore();
        if (layout.ArtRunsTo is { } bottom && bottom > layout.Art.Bottom)
        {
            // What is left of the picture first, then the same again upside down, which nobody can tell behind text.
            var toCard = SKMatrix.CreateScale((float)(picture.Width / art.Image.Width), (float)(picture.Height / art.Image.Height))
                .PostConcat(SKMatrix.CreateTranslation((float)picture.X, (float)picture.Y));
            using var more = art.Image.ToShader(SKShaderTileMode.Mirror, SKShaderTileMode.Mirror, isShrinking ? Shrinking : Enlarging, toCard);
            using var paint = new SKPaint { Shader = more };
            canvas.DrawRect(new RectMm(layout.Art.X, layout.Art.Bottom - .1, layout.Art.Width, bottom - layout.Art.Bottom + .1).ToSkia(), paint);
        }
        return new PlacedArt(layout.Art, picture);
    }

    private static IEnumerable<CardWarning> CheckArt(OpenedArt art, PlacedArt placed)
    {
        var dpi = art.Width / placed.Picture.Width * ArtGeometry.MmPerInch;
        if (dpi < SharpEnoughDpi)
            yield return new(CardPart.Art, $"The art will look soft in print: about {dpi:0} dots per inch, and {SharpEnoughDpi:0} or more is best. Use a larger picture or zoom out.");

        const double hair = .05;
        var (area, picture) = (placed.Area, placed.Picture);
        if (picture.X <= area.X + hair && picture.Y <= area.Y + hair && picture.Right >= area.Right - hair && picture.Bottom >= area.Bottom - hair)
            yield break;
        var card = CardFormat.Standard;
        yield return new(CardPart.Art, area.X < 0 || area.Y < 0 || area.Right > card.WidthMm || area.Bottom > card.HeightMm
            ? "The art doesn't reach past the cut edge, so a sliver of frame may show there. Zoom in a little."
            : "The art doesn't fill its space. Zoom in a little.");
    }
}

using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Rendering.Creator.Real;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

public sealed class CustomCardRenderer : ICustomCardRenderer
{
    internal static readonly SKSamplingOptions Shrinking = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private static readonly SKSamplingOptions Enlarging = new(SKCubicResampler.Mitchell);

    /// <summary>Art looks soft in print below this many dots per inch.</summary>
    public const double SharpEnoughDpi = 250;

    private const double PreviewBelowDpi = 400;
    private readonly ArtCache _art;
    private readonly FrameParts _parts;
    private readonly FrameStyles _styles;

    public CustomCardRenderer(IImageLibrary library, IFramePack pack)
    {
        _art = new(library);
        _parts = new(pack);
        _styles = new(_parts);
        Styles = [.. _styles.All.Select(s => s.Info)];
    }

    public IReadOnlyList<FrameStyleInfo> Styles { get; }

    public bool Suits(CustomFace face, string style) => _styles.Find(style).Suits(face);

    public int? ArtDpi(CustomFace face, int width, int height)
    {
        var area = _styles.Find(face.Style).Layout(face, FramePalette.For(face)).Art;
        return (int)Math.Round(width / face.Crop.Place(width, height, area).Width * ArtGeometry.MmPerInch);
    }

    public async Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default)
    {
        if (_styles.Find(face.Style).Parts(face) is { Count: > 0 } needed)
            await _parts.PrepareAsync(needed, cancel);
        return await Task.Run(() => DrawNow(face, dpi, cancel), cancel);
    }

    public async Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default)
    {
        if (_parts.Sets.FileFor(symbol) is not { } file) return null;
        await _parts.PrepareAsync([file], cancel);
        return await Task.Run(() => _parts.Sets.Open(symbol)?.ToPng(height: 48), cancel);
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
        var style = _styles.Find(face.Style);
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
        var focus = crop.IsAutomatic ? ArtFocus.Of(art.Image) : null;
        var picture = focus?.Place(art.Width, art.Height, layout.Art, Seen(layout)) ?? crop.Place(art.Width, art.Height, layout.Art);
        canvas.Save();
        using (var clip = Pen.Facet(layout.Art, layout.ArtCorner))
            canvas.ClipPath(clip, SKClipOperation.Intersect, antialias: true);
        var isShrinking = picture.Width * canvas.TotalMatrix.ScaleX < art.Image.Width;
        canvas.DrawImage(art.Image, picture.ToSkia(), isShrinking ? Shrinking : Enlarging);
        var isCarriedUp = focus is { CanGrowUp: true } && picture.Y > layout.Art.Y;
        if (isCarriedUp)
        {
            // The clear strip at the top of the picture, back and forth, up to the top of the card.
            using var strip = art.Image.Subset(new SKRectI(0, 0, art.Image.Width, Math.Max(1, (int)(focus!.PlainTop * art.Image.Height))));
            var toCard = SKMatrix.CreateScale((float)(picture.Width / art.Image.Width), (float)(picture.Height / art.Image.Height))
                .PostConcat(SKMatrix.CreateTranslation((float)picture.X, (float)picture.Y));
            using var more = strip.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Mirror, isShrinking ? Shrinking : Enlarging, toCard);
            using var paint = new SKPaint { Shader = more };
            canvas.DrawRect(new RectMm(layout.Art.X, layout.Art.Y, layout.Art.Width, picture.Y - layout.Art.Y + .05).ToSkia(), paint);
        }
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
        return new PlacedArt(layout.Art, picture) { IsCarriedUp = isCarriedUp };
    }

    /// <summary>The part of the art between the boxes, where it can be seen.</summary>
    private static RectMm Seen(FrameLayout layout)
    {
        var art = layout.Art;
        var (top, bottom) = (Math.Max(art.Y, 0), Math.Min(art.Bottom, CardFormat.Standard.HeightMm));
        foreach (var box in new[] { layout.Title, layout.Type, layout.HasText ? layout.Text : layout.Type })
        {
            if (box.Right <= art.X + 1 || box.X >= art.Right - 1 || box.Bottom <= top || box.Y >= bottom) continue;
            if (box.CentreY < art.CentreY) top = box.Bottom;
            else bottom = box.Y;
        }
        var (left, right) = (Math.Max(art.X, 0), Math.Min(art.Right, CardFormat.Standard.WidthMm));
        return bottom - top < 10 ? art : new RectMm(left, top, right - left, bottom - top);
    }

    private static IEnumerable<CardWarning> CheckArt(OpenedArt art, PlacedArt placed)
    {
        var dpi = art.Width / placed.Picture.Width * ArtGeometry.MmPerInch;
        if (dpi < SharpEnoughDpi)
            yield return new(CardPart.Art, $"The art will look soft in print: about {dpi:0} dots per inch, and {SharpEnoughDpi:0} or more is best. Use a larger picture or zoom out.");

        const double hair = .05;
        var (area, picture) = (placed.Area, placed.Picture);
        if (picture.X <= area.X + hair && (placed.IsCarriedUp || picture.Y <= area.Y + hair) && picture.Right >= area.Right - hair && picture.Bottom >= area.Bottom - hair)
            yield break;
        var card = CardFormat.Standard;
        yield return new(CardPart.Art, area.X < 0 || area.Y < 0 || area.Right > card.WidthMm || area.Bottom > card.HeightMm
            ? "The art doesn't reach past the cut edge, so a sliver of frame may show there. Zoom in a little."
            : "The art doesn't fill its space. Zoom in a little.");
    }
}

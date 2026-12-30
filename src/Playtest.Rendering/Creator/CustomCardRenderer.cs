using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Rendering.Creator.Real;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

public sealed class CustomCardRenderer : ICustomCardRenderer
{
    internal static readonly SKSamplingOptions Shrinking = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    internal static readonly SKSamplingOptions Enlarging = new(SKCubicResampler.Mitchell);

    /// <summary>Art looks soft in print below this.</summary>
    public const double SharpEnoughDpi = 250;

    private const double PreviewBelowDpi = 400;
    private readonly ArtCache _art;
    private readonly EdgeFill _gaps = new();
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

    private enum Layers { Joined, Apart, ArtOnly }

    public Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default, bool isQuick = false) =>
        DrawAsync(face, dpi, Layers.Joined, isQuick, cancel);

    public Task<DrawnCard> DrawLayersAsync(CustomFace face, double dpi, bool isArtOnly = false, bool isQuick = false, CancellationToken cancel = default) =>
        DrawAsync(face, dpi, isArtOnly ? Layers.ArtOnly : Layers.Apart, isQuick, cancel);

    private async Task<DrawnCard> DrawAsync(CustomFace face, double dpi, Layers layers, bool isQuick, CancellationToken cancel)
    {
        if (_styles.Find(face.Style).Parts(face) is { Count: > 0 } needed)
            await _parts.PrepareAsync(needed, cancel);
        return await Task.Run(() => DrawNow(face, dpi, layers, isQuick, cancel), cancel);
    }

    public async Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default)
    {
        if (_parts.Sets.FileFor(symbol) is not { } file) return null;
        await _parts.PrepareAsync([file], cancel);
        return await Task.Run(() => _parts.Sets.Open(symbol)?.ToPng(height: 48), cancel);
    }

    public async Task<IReadOnlyDictionary<string, byte[]>> DrawTextSymbolsAsync(IReadOnlyCollection<string> codes, CancellationToken cancel = default)
    {
        var sheet = _parts.Symbols;
        try
        {
            await _parts.PrepareAsync([.. codes.Select(sheet.FileFor).OfType<string>()], cancel);
        }
        catch (OutsideServiceException)
        {
            sheet = null; // our own shapes will do
        }
        return await Task.Run(() => codes.Distinct().ToDictionary(c => c, c => DrawTextSymbol(c, sheet)), cancel);
    }

    private static byte[] DrawTextSymbol(string code, SymbolSheet? sheet)
    {
        const int size = 48;
        using var bitmap = new SKBitmap((int)Math.Ceiling(size * ManaSymbols.Width(code, sheet)), size);
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap))
            ManaSymbols.Draw(canvas, code, 0, size / 2.0, size, sheet);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    public Task<byte[]?> DrawArtAsync(string artKey, CancellationToken cancel = default) => Task.Run(() =>
    {
        const double side = 800;
        if (_art.Open(artKey, isPreview: true) is not { } art) return null;
        var scale = Math.Min(1, side / Math.Max(art.Image.Width, art.Image.Height));
        using var bitmap = new SKBitmap(new SKImageInfo(Math.Max(1, (int)(art.Image.Width * scale)), Math.Max(1, (int)(art.Image.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var pixels = bitmap.PeekPixels())
            art.Image.ScalePixels(pixels, Shrinking);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 80);
        return jpeg.ToArray();
    }, cancel);

    private DrawnCard DrawNow(CustomFace face, double dpi, Layers layers, bool isQuick, CancellationToken cancel)
    {
        using var below = new Sheet(dpi, SKAlphaType.Opaque);
        using var frame = layers == Layers.Apart ? new Sheet(dpi, SKAlphaType.Premul) : null;
        using var words = layers == Layers.Apart ? new Sheet(dpi, SKAlphaType.Premul) : null;
        using var front = layers != Layers.Joined && face.InFront is { Count: > 0 } ? new Sheet(dpi, SKAlphaType.Premul) : null;
        var isArtOnly = layers == Layers.ArtOnly;
        var art = _art.Open(face.ArtKey, isPreview: dpi < PreviewBelowDpi);
        var drawn = Draw(below.Canvas, isArtOnly ? null : (frame ?? below).Canvas, (front ?? below).Canvas, isArtOnly ? null : (words ?? below).Canvas, face, art, isQuick, cancel);
        cancel.ThrowIfCancellationRequested();
        return drawn with { Png = below.ToPng(), Frame = frame?.ToPng(), Words = words?.ToPng(), InFront = front?.ToPng() };
    }

    // One unit is a millimetre, and 0,0 the card's cut corner.
    private sealed class Sheet : IDisposable
    {
        public Sheet(double dpi, SKAlphaType alpha)
        {
            const double bleed = ArtGeometry.MpcBleedMm;
            var all = CardFormat.Standard.WithBleed(bleed);
            var (width, height) = CardFormat.Standard.PixelSize(bleed, dpi);
            Bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, alpha));
            if (alpha != SKAlphaType.Opaque) Bitmap.Erase(SKColors.Transparent);
            Canvas = new SKCanvas(Bitmap);
            Canvas.Scale((float)(width / all.Width), (float)(height / all.Height));
            Canvas.Translate((float)bleed, (float)bleed);
        }

        public SKBitmap Bitmap { get; }
        public SKCanvas Canvas { get; }

        public byte[] ToPng()
        {
            using var png = Bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }

        public void Dispose()
        {
            Canvas.Dispose();
            Bitmap.Dispose();
        }
    }

    private DrawnCard Draw(SKCanvas canvas, SKCanvas? frame, SKCanvas front, SKCanvas? words, CustomFace face, OpenedArt? art, bool isQuick, CancellationToken cancel)
    {
        var style = _styles.Find(face.Style);
        var colours = FramePalette.For(face);
        var layout = style.Layout(face, colours);
        var text = FaceText.Prepare(face, ref layout);

        var warnings = new List<CardWarning>();
        style.DrawBehindArt(canvas, layout, colours);
        PlacedArt? placed = null;
        OpenedArt? shown = null;
        var isRough = false;
        if (art is not null)
        {
            var part = face.Crop.IsCut ? Cut(art, face.Crop) : art;
            var kept = face.Crop.IsAutomatic
                ? ArtFocus.Of(part.Image).Place(part.Width, part.Height, layout.Art, Seen(layout))
                : face.Crop.Kept(face.Crop.Place(art.Width, art.Height, layout.Art));
            if (Covers(kept, layout.Art))
            {
                DrawArt(canvas, part, kept, layout);
            }
            else
            {
                DrawWithFilledGaps(canvas, face, part, kept, layout, isQuick, cancel);
                isRough = isQuick;
            }
            shown = part;
            placed = new PlacedArt(layout.Art, face.Crop.Whole(kept)) { Kept = kept };
            warnings.AddRange(CheckArt(part, kept));
        }
        // Only those, as making any other solid would harden its shadows.
        var seeThrough = frame is not null && (frame != canvas || face.Solid != FramePart.None) ? SeeThrough(style, layout, text, colours) : FramePart.None;
        var solid = face.Solid & seeThrough;
        if (frame is not null) SolidParts.DrawFrame(frame, layout, solid, () => style.DrawOverArt(frame, layout, colours));
        if (shown is { } picture && placed is not null && face.InFront is { Count: > 0 } strokes)
            DrawInFront(front, picture, placed, strokes);
        if (words is not null) text.Draw(words, colours, solid);

        warnings.InsertRange(0, text.Warnings);
        if (art is null)
            warnings.Add(new(CardPart.Art, face.ArtKey is null ? "This card has no art yet." : "The art is missing from this PC's library. Add it again."));
        return new DrawnCard([], text.Regions, warnings) { Art = placed, IsRough = isRough, SeeThrough = seeThrough };
    }

    private static FramePart SeeThrough(IFrameStyle style, FrameLayout layout, FaceText text, FramePalette colours)
    {
        using var sheet = new Sheet(SolidParts.PixelsPerMm * ArtGeometry.MmPerInch, SKAlphaType.Premul);
        style.DrawOverArt(sheet.Canvas, layout, colours);
        text.DrawStatsBox(sheet.Canvas, colours);
        return SolidParts.SeenThrough(layout, sheet.Bitmap);
    }

    private static OpenedArt Cut(OpenedArt art, ArtCrop crop)
    {
        var kept = crop.Kept(new RectMm(0, 0, art.Image.Width, art.Image.Height));
        var (left, top) = ((int)Math.Round(kept.X), (int)Math.Round(kept.Y));
        var part = new SKRectI(left, top, Math.Max(left + 1, (int)Math.Round(kept.Right)), Math.Max(top + 1, (int)Math.Round(kept.Bottom)));
        return new OpenedArt(art.Image.Subset(part), Math.Max(1, art.Width * part.Width / art.Image.Width), Math.Max(1, art.Height * part.Height / art.Image.Height));
    }

    private static bool Covers(RectMm picture, RectMm area)
    {
        const double hair = .02;
        return picture.X <= area.X + hair && picture.Y <= area.Y + hair && picture.Right >= area.Right - hair && picture.Bottom >= area.Bottom - hair;
    }

    private void DrawWithFilledGaps(SKCanvas canvas, CustomFace face, OpenedArt art, RectMm picture, FrameLayout layout, bool isQuick, CancellationToken cancel)
    {
        var area = layout.Art with { Height = Math.Max(layout.Art.Bottom, layout.ArtRunsTo ?? 0) - layout.Art.Y };
        // Always from the small copy, so that the print is filled just like the screen.
        var small = _art.Open(face.ArtKey, isPreview: true);
        var filling = _gaps.For($"{face.ArtKey} {face.Crop.PutBack()}", small is null ? art : face.Crop.IsCut ? Cut(small, face.Crop) : small, picture, area, isQuick, cancel);
        var sampling = SamplingFor(canvas, art, picture);
        canvas.Save();
        using (var clip = Pen.Facet(layout.Art, layout.ArtCorner))
            canvas.ClipPath(clip, SKClipOperation.Intersect, antialias: true);
        EdgeFill.Draw(canvas, filling, art, picture, area, sampling);
        canvas.Restore();
        if (area.Bottom > layout.Art.Bottom)
        {
            canvas.Save();
            canvas.ClipRect(new RectMm(area.X, layout.Art.Bottom - .1, area.Width, area.Bottom - layout.Art.Bottom + .1).ToSkia());
            EdgeFill.Draw(canvas, filling, art, picture, area, sampling);
            canvas.Restore();
        }
    }

    private static SKSamplingOptions SamplingFor(SKCanvas canvas, OpenedArt art, RectMm picture) =>
        picture.Width * canvas.TotalMatrix.ScaleX < art.Image.Width ? Shrinking : Enlarging;

    private static void DrawArt(SKCanvas canvas, OpenedArt art, RectMm picture, FrameLayout layout)
    {
        var sampling = SamplingFor(canvas, art, picture);
        canvas.Save();
        using (var clip = Pen.Facet(layout.Art, layout.ArtCorner))
            canvas.ClipPath(clip, SKClipOperation.Intersect, antialias: true);
        canvas.DrawImage(art.Image, picture.ToSkia(), sampling);
        canvas.Restore();
        if (layout.ArtRunsTo is not { } bottom || bottom <= layout.Art.Bottom) return;
        // What is left of the picture, then the same upside down, which nobody can tell behind text.
        var toCard = SKMatrix.CreateScale((float)(picture.Width / art.Image.Width), (float)(picture.Height / art.Image.Height))
            .PostConcat(SKMatrix.CreateTranslation((float)picture.X, (float)picture.Y));
        using var more = art.Image.ToShader(SKShaderTileMode.Mirror, SKShaderTileMode.Mirror, sampling, toCard);
        using var paint = new SKPaint { Shader = more };
        canvas.DrawRect(new RectMm(layout.Art.X, layout.Art.Bottom - .1, layout.Art.Width, bottom - layout.Art.Bottom + .1).ToSkia(), paint);
    }

    // Also outside the art's own window, as far as the picture goes.
    private static void DrawInFront(SKCanvas canvas, OpenedArt art, PlacedArt placed, IReadOnlyList<BrushStroke> strokes)
    {
        const double softness = .04;
        canvas.Save();
        canvas.ClipRect(placed.Kept.ToSkia(), SKClipOperation.Intersect, antialias: true);
        canvas.SaveLayer();
        foreach (var stroke in strokes)
        {
            if (stroke.PointsOn(placed.Picture) is not { Count: > 0 } points || stroke.WidthOn(placed.Picture) is not (> 0 and var width)) continue;
            using var line = new SKPathBuilder();
            line.MoveTo((float)points[0].X, (float)points[0].Y);
            foreach (var (x, y) in points)
                line.LineTo((float)x, (float)y);
            using var path = line.Detach();
            using var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(width * softness));
            using var paint = new SKPaint
            {
                IsStroke = true, StrokeWidth = (float)width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true,
                MaskFilter = soft, BlendMode = stroke.IsErasing ? SKBlendMode.DstOut : SKBlendMode.SrcOver,
            };
            canvas.DrawPath(path, paint);
        }
        using (var keep = new SKPaint { BlendMode = SKBlendMode.SrcIn })
            canvas.DrawImage(art.Image, placed.Kept.ToSkia(), SamplingFor(canvas, art, placed.Kept), keep);
        canvas.Restore();
        canvas.Restore();
    }

    // Where no box covers the art.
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

    private static IEnumerable<CardWarning> CheckArt(OpenedArt art, RectMm picture)
    {
        var dpi = art.Width / picture.Width * ArtGeometry.MmPerInch;
        if (dpi < SharpEnoughDpi)
            yield return new(CardPart.Art, $"The art will look soft in print: about {dpi:0} dots per inch, and {SharpEnoughDpi:0} or more is best. Use a larger picture or zoom out.");
    }
}

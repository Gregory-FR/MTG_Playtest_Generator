using System.Collections.Concurrent;
using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>The real set symbols, in the colour of the card's rarity.</summary>
internal sealed class SetSymbols(IFramePack pack, FrameParts parts)
{
    private const string Folder = "img/setSymbols/official/";

    /// <summary>The usual height on a card, and the widest one may be. Millimetres.</summary>
    private const double Height = 3.7, Widest = 7.4;

    // The colours the printed ones have, from side to side.
    private static readonly Dictionary<string, SKColor[]> Shades = new()
    {
        ["u"] = Shade(0x536E78, 0x829BA5, 0xD9EAF3),
        ["r"] = Shade(0x7F6E41, 0xAE975F, 0xE3CD99),
        ["m"] = Shade(0xBB3426, 0xE07E25, 0xF39921),
        ["s"] = Shade(0x612C75, 0x7B5190, 0xBF99C3),
    };

    private readonly ConcurrentDictionary<string, SKPicture> _open = new();

    /// <summary>The files a symbol needs: none or one.</summary>
    public string? FileFor(string symbol) => Find(symbol)?.File;

    /// <summary>The symbol ready to draw, or null if there is none.</summary>
    /// <param name="symbol">A set's code and a rarity letter, such as khm-m.</param>
    public SetSymbol? Open(string symbol)
    {
        if (Find(symbol) is not var (file, rarity, isIcon)) return null;
        if (file.EndsWith(".png", StringComparison.Ordinal))
            return parts.Picture(file) is var image ? new SetSymbol(image, null, image.Width, image.Height) : null;

        var name = isIcon ? $"{file} {rarity}" : file;
        if (!_open.TryGetValue(name, out var picture))
        {
            try
            {
                picture = SimpleSvg.Read(pack.Read(file));
            }
            catch (Exception e) when ((isIcon && e is IOException) || e is InvalidDataException)
            {
                return null; // a card is still a card without its symbol, or this is only measuring before anything is fetched
            }
            picture = _open[name] = isIcon ? Colour(picture, rarity) : picture;
        }
        return new SetSymbol(null, picture, picture.CullRect.Width, picture.CullRect.Height);
    }

    private (string File, string Rarity, bool IsIcon)? Find(string symbol)
    {
        if (SetRarity.Split(symbol) is not ({ Length: > 0 } set, var rarity)) return null;
        string[] rarities = [rarity, "r", "m", "u", "c", "s"];
        if ((from r in rarities from kind in new[] { "svg", "png" } select $"{Folder}{set}-{r}.{kind}").FirstOrDefault(pack.Names.Contains) is { } file)
            return (file, rarity, false);
        return pack.IconFor(set) is { } icon ? (icon, rarity, true) : null;
    }

    /// <summary>Gives a plain black symbol its rarity's colours: black edged with white for commons, or shaded and edged with black.</summary>
    private static SKPicture Colour(SKPicture icon, string rarity)
    {
        var (width, height) = (icon.CullRect.Width, icon.CullRect.Height);
        var edge = Math.Max(height, width / 2) * .04f;
        var shades = Shades.GetValueOrDefault(rarity);
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, width + 2 * edge, height + 2 * edge));
        canvas.Translate(edge, edge);

        using (var tint = SKColorFilter.CreateBlendMode(shades is null ? SKColors.White : SKColors.Black, SKBlendMode.SrcIn))
        using (var paint = new SKPaint { ColorFilter = tint })
        {
            canvas.SaveLayer(paint);
            for (var i = 0; i < 24; i++)
                canvas.DrawPicture(icon, edge * MathF.Cos(i * MathF.Tau / 24), edge * MathF.Sin(i * MathF.Tau / 24));
            canvas.Restore();
        }

        canvas.SaveLayer();
        canvas.DrawPicture(icon);
        using (var shader = SKShader.CreateLinearGradient(new(0, 0), new(width, 0), shades ?? [SKColors.Black, SKColors.Black], SKShaderTileMode.Clamp))
        using (var fill = new SKPaint { Shader = shader, BlendMode = SKBlendMode.SrcIn })
            canvas.DrawRect(new SKRect(-edge, -edge, width + edge, height + edge), fill);
        canvas.Restore();
        return recorder.EndRecording();
    }

    private static SKColor[] Shade(uint side, uint between, uint middle) =>
        [.. new[] { side, between, middle, between, side }.Select(c => new SKColor(c | 0xFF000000))];

    /// <summary>One symbol, as a picture or a drawing.</summary>
    internal sealed record SetSymbol(SKImage? Image, SKPicture? Drawing, double Width, double Height)
    {
        /// <summary>How wide it is on a card.</summary>
        public double WidthOnCard => Width * Scale;

        private double Scale => Math.Min(SetSymbols.Height / Height, Widest / Width);

        /// <summary>By itself on nothing, this many pixels high.</summary>
        public byte[] ToPng(int height)
        {
            var width = Math.Clamp((int)Math.Ceiling(Width / Height * height), 1, height * 4);
            using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear();
                // Symbols are never drawn larger than on a card, so the canvas is made to be that size.
                var space = new RectMm(0, 0, WidthOnCard, WidthOnCard * Height / Width);
                canvas.Scale((float)Math.Min(width / space.Width, height / space.Height));
                Draw(canvas, space, isCentred: true);
            }
            return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }

        /// <summary>Draws it with its right side at the end of a type line, or in the middle of a spot made for it.</summary>
        public void Draw(SKCanvas canvas, RectMm area, bool isCentred)
        {
            var scale = isCentred ? Math.Min(Scale, Math.Min(area.Width / Width, area.Height / Height)) : Scale;
            var place = new RectMm(isCentred ? area.CentreX - Width * scale / 2 : area.Right - Width * scale, area.CentreY - Height * scale / 2, Width * scale, Height * scale);
            if (Image is not null)
            {
                canvas.DrawImage(Image, place.ToSkia(), CustomCardRenderer.Shrinking);
                return;
            }
            canvas.Save();
            canvas.Translate((float)place.X, (float)place.Y);
            canvas.Scale((float)scale);
            canvas.DrawPicture(Drawing);
            canvas.Restore();
        }
    }
}

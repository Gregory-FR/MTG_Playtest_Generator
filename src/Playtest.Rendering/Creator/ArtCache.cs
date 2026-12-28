using System.Collections.Concurrent;
using Playtest.Core.Images;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <param name="Image">Possibly smaller than the art really is.</param>
internal sealed record OpenedArt(SKImage Image, int Width, int Height);

/// <summary>Keeps a screen-sized copy of recent art, so typing doesn't reopen a large picture each time.</summary>
internal sealed class ArtCache(IImageLibrary library)
{
    private const int PreviewSide = 1600, MaxRemembered = 4;
    private readonly ConcurrentDictionary<string, OpenedArt> _small = new();

    /// <summary>Null when the picture is no longer in the library.</summary>
    public OpenedArt? Open(string? key, bool isPreview)
    {
        if (key is null || !library.Contains(key))
            return null;
        if (!isPreview)
            return Read(key);
        if (_small.TryGetValue(key, out var ready))
            return ready;

        var small = Shrink(Read(key));
        if (_small.Count >= MaxRemembered)
            _small.Clear(); // a preview may still be using one, so they are left for the garbage collector
        return _small[key] = small;
    }

    private OpenedArt Read(string key)
    {
        using var stream = library.OpenRead(key);
        using var data = SKData.Create(stream);
        using var image = SKImage.FromEncodedData(data) ?? throw new InvalidDataException("A library image can't be read.");
        return new OpenedArt(image.ToRasterImage(ensurePixelData: true), image.Width, image.Height);
    }

    private static OpenedArt Shrink(OpenedArt art)
    {
        var scale = (double)PreviewSide / Math.Max(art.Width, art.Height);
        if (scale >= 1) return art;
        var info = new SKImageInfo(Math.Max(1, (int)(art.Width * scale)), Math.Max(1, (int)(art.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        using (var pixels = bitmap.PeekPixels())
            art.Image.ScalePixels(pixels, CustomCardRenderer.Shrinking);
        art.Image.Dispose();
        return art with { Image = SKImage.FromBitmap(bitmap) };
    }
}

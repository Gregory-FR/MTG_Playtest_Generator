using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Playtest.Core.Images;
using Playtest.Services.Http;

namespace Playtest.Services.Images;

/// <summary>
/// Remembers which library image each file from the internet became, so nothing is fetched again after a restart.
/// A plain text file with one line added per fetch: rewriting a long list each time would be slow,
/// and losing it only means fetching again.
/// </summary>
/// <param name="atOnce">How many are fetched at the same time.</param>
public sealed partial class FetchedImages(string path, IImageLibrary library, int atOnce)
{
    public sealed record Image(string LibraryKey, int Width, int Height);

    private readonly ConcurrentDictionary<(string FileId, bool FullSize), Image> _images = Read(path);
    private readonly SharedWork<(string FileId, bool FullSize), Image> _work = new(atOnce);
    private readonly Lock _writing = new();

    public IEnumerable<string> LibraryKeys => _images.Values.Select(i => i.LibraryKey);

    /// <summary>An image fetched earlier that is still in the library.</summary>
    public Image? Have(string fileId, bool fullSize) =>
        _images.GetValueOrDefault((fileId, fullSize)) is { } image && library.Contains(image.LibraryKey) ? image : null;

    /// <summary>The image, fetched only if it isn't here yet. Everyone who asks for it at the same time shares one fetch.</summary>
    /// <param name="fetch">Puts the image in the library and returns its key.</param>
    public async Task<Image> GetAsync(string fileId, bool fullSize, Func<CancellationToken, Task<string>> fetch, CancellationToken cancel) =>
        Have(fileId, fullSize) ?? await _work.RunAsync((fileId, fullSize), async stop =>
        {
            if (Have(fileId, fullSize) is { } ready) return ready; // someone else just finished it
            var image = Measure(await fetch(stop));
            Add(fileId, fullSize, image);
            return image;
        }, cancel);

    private Image Measure(string key)
    {
        using var stream = library.OpenRead(key);
        return ImageHeader.TryReadPng(stream) is { } header
            ? new Image(key, header.Width, header.Height)
            : throw new ImageRejectedException(ImageRejection.Damaged);
    }

    private void Add(string fileId, bool fullSize, Image image)
    {
        _images[(fileId, fullSize)] = image;
        try
        {
            lock (_writing)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.AppendAllText(path, string.Create(CultureInfo.InvariantCulture,
                    $"{fileId} {(fullSize ? "full" : "preview")} {image.LibraryKey} {image.Width} {image.Height}\n"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Still remembered until the app closes.
        }
    }

    private static ConcurrentDictionary<(string, bool), Image> Read(string path)
    {
        var images = new ConcurrentDictionary<(string, bool), Image>();
        try
        {
            if (File.Exists(path))
            {
                foreach (var line in File.ReadLines(path).Select(l => LinePattern().Match(l)).Where(m => m.Success))
                {
                    images[(line.Groups[1].Value, line.Groups[2].Value == "full")] = new Image(line.Groups[3].Value,
                        int.Parse(line.Groups[4].Value, CultureInfo.InvariantCulture), int.Parse(line.Groups[5].Value, CultureInfo.InvariantCulture));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return images;
    }

    [GeneratedRegex(@"\A([A-Za-z0-9_-]{10,200}) (preview|full) ([0-9a-f]{64}) ([1-9][0-9]{0,5}) ([1-9][0-9]{0,5})\z")]
    private static partial Regex LinePattern();
}

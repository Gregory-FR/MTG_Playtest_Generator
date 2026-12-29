using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Playtest.Services.Images;

/// <summary>
/// Remembers which library image each file from the internet became, so nothing is fetched again after a restart.
/// A plain text file with one line added per fetch: rewriting a long list each time would be slow,
/// and losing it only means fetching again.
/// </summary>
public sealed partial class FetchedImages(string path)
{
    public sealed record Image(string LibraryKey, int Width, int Height);

    private readonly ConcurrentDictionary<(string FileId, bool FullSize), Image> _images = Read(path);
    private readonly Lock _writing = new();

    public IEnumerable<string> LibraryKeys => _images.Values.Select(i => i.LibraryKey);

    public Image? Find(string fileId, bool fullSize) => _images.GetValueOrDefault((fileId, fullSize));

    public void Add(string fileId, bool fullSize, Image image)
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

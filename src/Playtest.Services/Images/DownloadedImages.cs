using Playtest.Core.Images;
using Playtest.Services.Scryfall;

namespace Playtest.Services.Images;

/// <summary>Includes frame previews the app drew itself. They are on no list, but their size gives them away.</summary>
public sealed class DownloadedImages(IEnumerable<FetchedImages> lists, string libraryFolder) : IDownloadedImages
{
    private readonly DateTime _opened = DateTime.UtcNow;
    private IReadOnlyCollection<string>? _before = [.. lists.SelectMany(l => l.LibraryKeys).Distinct()];

    public IReadOnlyCollection<string> TakeFromBefore() =>
        Interlocked.Exchange(ref _before, null) is { } listed ? [.. listed.Union(DrawnFrames())] : [];

    private List<string> DrawnFrames()
    {
        var found = new List<string>();
        try
        {
            if (!Directory.Exists(libraryFolder)) return found;
            foreach (var file in new DirectoryInfo(libraryFolder).EnumerateFiles("*.png").Where(f => f.LastWriteTimeUtc < _opened))
            {
                using var stream = file.OpenRead();
                if (ImageHeader.TryReadPng(stream) is { } image && (image.Width, image.Height) == FrameArt.PreviewSize)
                    found.Add(Path.GetFileNameWithoutExtension(file.Name));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Tried again the next time the app is opened.
        }
        return found;
    }
}

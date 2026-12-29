using Playtest.Core.Images;
using Playtest.Services.Drives;
using Playtest.Services.Scryfall;

namespace Playtest.Services.Images;

/// <summary>Also counts previews of cards in real frames, which the app drew itself. Those aren't on any list, but their size gives them away.</summary>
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
            var start = new byte[64];
            foreach (var file in new DirectoryInfo(libraryFolder).EnumerateFiles("*.png").Where(f => f.LastWriteTimeUtc < _opened))
            {
                using var stream = file.OpenRead();
                var read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
                if (ImageHeader.TryRead(start.AsSpan(0, read)) is { } image && (image.Width, image.Height) == FrameArt.PreviewSize)
                    found.Add(Path.GetFileNameWithoutExtension(file.Name));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The rest gets another chance the next time the app is opened.
        }
        return found;
    }
}

using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Services.Images;

namespace Playtest.Services.Drives;

public sealed class DriveArtFinder(ISettingsStore settings, DriveSources drives, DriveDownloads downloads) : IArtFinder
{
    public int Order => 100;

    public bool Handles(ArtRef art) => art.Kind == ArtKind.Drive;

    public async Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default)
    {
        var options = new List<ArtOption>();
        var seen = new HashSet<string>();
        await foreach (var (source, drive) in OpenAllAsync(cancel))
        {
            foreach (var match in drive.Names.Find(cardName).Where(m => seen.Add(m.File.Id)))
            {
                options.Add(OptionFor(source, match.File, match.Style));
            }
        }
        return options;
    }

    public async Task<ArtOption?> DescribeAsync(ArtRef art, CancellationToken cancel = default)
    {
        await foreach (var (source, drive) in OpenAllAsync(cancel))
            if (drive.ById.TryGetValue(art.Key, out var file)) return OptionFor(source, file, art.Label);
        return null;
    }

    private ArtOption OptionFor(ArtSource source, DriveFile file, string style)
    {
        var full = downloads.Have(file.Id, fullSize: true);
        var art = new ArtRef(ArtKind.Drive, file.Id, style, full?.LibraryKey, downloads.Have(file.Id, fullSize: false)?.LibraryKey);
        return new ArtOption(art, style, source.Name)
        {
            Details = file.Name,
            Dpi = full is null ? null : DpiOf(full),
            NeedsFrame = source.Kind == ArtSourceKind.ArtOnly,
        };
    }

    public async Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default)
    {
        if (downloads.Have(art.Key, fullSize: false) is { } ready)
            return art with { PreviewKey = ready.LibraryKey };
        await foreach (var (_, drive) in OpenAllAsync(cancel))
        {
            if (drive.ById.TryGetValue(art.Key, out var file))
                return art with { PreviewKey = (await downloads.PreviewAsync(file, cancel)).LibraryKey };
        }
        throw new OutsideServiceException("This art came from a Drive that isn't in your list, so there's no small picture of it.");
    }

    public async Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default) =>
        art with { LibraryKey = (await downloads.FullSizeAsync(art.Key, cancel)).LibraryKey };

    private async IAsyncEnumerable<(ArtSource Source, DriveSources.Loaded Drive)> OpenAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancel)
    {
        AppSettings current;
        try { current = await settings.LoadAsync(cancel); }
        catch (SavedFileException) { yield break; } // the main screen already says so

        foreach (var source in current.Sources)
        {
            DriveSources.Loaded? drive = null;
            try { drive = await drives.OpenAsync(source.DriveFolderId, cancel); }
            catch (Exception e) when (e is SavedFileException or ArgumentException) { } // the Drives window already says so
            if (drive is not null)
                yield return (source, drive);
        }
    }

    private static int DpiOf(FetchedImages.Image image)
    {
        var card = CardFormat.Standard;
        var printed = card.WithBleed(ArtGeometry.DetectBleedMm(image.Width, image.Height, card));
        return (int)Math.Round(image.Width / (printed.Width / ArtGeometry.MmPerInch));
    }
}

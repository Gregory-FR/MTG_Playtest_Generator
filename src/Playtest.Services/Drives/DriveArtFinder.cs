using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Services.Images;

namespace Playtest.Services.Drives;

/// <summary>Finds art in every Drive the person added, in the order they put them.</summary>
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
                var full = downloads.Have(match.File.Id, fullSize: true);
                var art = new ArtRef(ArtKind.Drive, match.File.Id, match.Style, full?.LibraryKey, downloads.Have(match.File.Id, fullSize: false)?.LibraryKey);
                options.Add(new ArtOption(art, match.Style, source.Name)
                {
                    Dpi = full is null ? null : DpiOf(full),
                    NeedsFrame = source.Kind == ArtSourceKind.ArtOnly,
                });
            }
        }
        return options;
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
        catch (SavedFileException) { yield break; } // the main screen already says the settings can't be read

        foreach (var source in current.Sources)
        {
            DriveSources.Loaded? drive = null;
            try { drive = await drives.OpenAsync(source.DriveFolderId, cancel); }
            catch (Exception e) when (e is SavedFileException or ArgumentException) { } // the Drives window marks it as broken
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

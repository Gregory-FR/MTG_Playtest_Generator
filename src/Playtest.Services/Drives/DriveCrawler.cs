using Playtest.Core.Cards;
using Playtest.Core.Drives;

namespace Playtest.Services.Drives;

public sealed record DriveLimits
{
    public int MaxDepth { get; init; } = 10;
    public int MaxFolders { get; init; } = 2_000;
    public int MaxFiles { get; init; } = 50_000;

    /// <summary>Requests to Google at the same time.</summary>
    public int AtOnce { get; init; } = 4;
}

/// <summary>Lists a Drive and every folder inside it, one level at a time.</summary>
public sealed class DriveCrawler(IDriveLister lister, DriveLimits? limits = null, TimeProvider? clock = null)
{
    private readonly DriveLimits _limits = limits ?? new();

    private sealed record Place(string Id, string Path);

    public async Task<DriveIndex> CrawlAsync(string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default)
    {
        var root = await lister.ListAsync(folderId, cancel)
            ?? throw new OutsideServiceException("Google Drive won't show that folder. It may be private or deleted. Its owner needs to share it with \"Anyone with the link\".");

        // Shortcuts can point back at a folder already seen, or list one file twice.
        HashSet<string> seen = [folderId], seenFiles = [];
        List<DriveFile> files = [];
        List<string> unreadable = [];
        var (skipped, stoppedEarly, foldersRead) = (0, false, 1);

        List<(Place Place, DriveFolder? Folder)> level = [(new Place(folderId, ""), root)];
        for (var depth = 1; level.Count > 0; depth++)
        {
            var inside = new List<Place>();
            foreach (var (place, folder) in level)
            {
                if (folder is null) unreadable.Add(place.Path);
                foreach (var entry in folder?.Entries ?? [])
                {
                    if (entry.Kind != DriveEntryKind.Folder)
                    {
                        if (files.Count >= _limits.MaxFiles) stoppedEarly = true;
                        else if (seenFiles.Add(entry.Id)) files.Add(ToFile(entry, place.Path));
                    }
                    else if (entry.Name.StartsWith('!')) skipped++;
                    else if (seen.Contains(entry.Id)) continue;
                    else if (depth > _limits.MaxDepth || seen.Count >= _limits.MaxFolders) stoppedEarly = true;
                    else
                    {
                        seen.Add(entry.Id);
                        inside.Add(new Place(entry.Id, place.Path.Length == 0 ? entry.Name : place.Path + DriveFile.FolderSeparator + entry.Name));
                    }
                }
            }
            progress?.Report(new DriveProgress(foldersRead, files.Count));
            if (files.Count >= _limits.MaxFiles && inside.Count > 0) (stoppedEarly, inside) = (true, []);

            var listed = new DriveFolder?[inside.Count];
            var filesSoFar = files.Count;
            await Parallel.ForAsync(0, inside.Count, new ParallelOptions { MaxDegreeOfParallelism = _limits.AtOnce, CancellationToken = cancel }, async (i, stop) =>
            {
                listed[i] = await lister.ListAsync(inside[i].Id, stop);
                var more = listed[i]?.Entries.Count(e => e.Kind != DriveEntryKind.Folder) ?? 0;
                progress?.Report(new DriveProgress(Interlocked.Increment(ref foldersRead), Interlocked.Add(ref filesSoFar, more)));
            });
            level = [.. inside.Zip(listed)];
        }

        return new DriveIndex(folderId, root.Name, (clock ?? TimeProvider.System).GetUtcNow())
        {
            Files = files,
            SkippedFolders = skipped,
            UnreadableFolders = unreadable,
            StoppedEarly = stoppedEarly,
        };
    }

    private static DriveFile ToFile(DriveEntry entry, string path)
    {
        var usable = entry.Kind == DriveEntryKind.File && ArtFileName.IsUsableImage(entry.Name);
        return new DriveFile(entry.Id, entry.Name, path, usable ? DriveFileKind.Image : DriveFileKind.Other, usable ? entry.Preview : null);
    }
}

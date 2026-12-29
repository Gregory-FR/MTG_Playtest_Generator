using System.Collections.Concurrent;
using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Drives;

/// <summary>Keeps each Drive's list in its own file, and ready to search while the app is open.</summary>
public sealed class DriveSources(string folder, DriveCrawler crawler) : IDriveSources
{
    /// <summary>A saved list with its two ways of finding a file.</summary>
    internal sealed record Loaded(DriveIndex Index, ArtNameIndex Names, IReadOnlyDictionary<string, DriveFile> ById);

    private readonly ConcurrentDictionary<string, Loaded> _loaded = new();

    public Task<DriveIndex> ReadAsync(string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default) =>
        crawler.CrawlAsync(folderId, progress, cancel);

    public async Task SaveAsync(DriveIndex index, CancellationToken cancel = default)
    {
        var loaded = await PrepareAsync(index, cancel);
        await VersionedJson.WriteAsync(PathFor(index.FolderId), index, cancel);
        _loaded[index.FolderId] = loaded; // not just removed, or an OpenAsync still busy with the old file could put that back
    }

    public async Task<DriveIndex?> LoadAsync(string folderId, CancellationToken cancel = default) =>
        (await OpenAsync(folderId, cancel))?.Index;

    public async Task<(DriveIndex Index, DriveChanges Changes)> CheckAsync(
        string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default)
    {
        DriveIndex? before = null;
        try { before = await LoadAsync(folderId, cancel); }
        catch (SavedFileException) { } // a damaged list is replaced by the new one

        DriveIndex now;
        try
        {
            now = await crawler.CrawlAsync(folderId, progress, cancel);
        }
        catch (OutsideServiceException e) when (before is not null)
        {
            await SaveAsync(before with { Problem = e.Message }, cancel);
            throw;
        }

        before ??= new DriveIndex(folderId, now.Name, now.CheckedAt);
        now = KeepUnreadable(before, now);
        await SaveAsync(now, cancel);
        return (now, DriveChanges.Between(before, now));
    }

    public Task ForgetAsync(string folderId, CancellationToken cancel = default)
    {
        _loaded.TryRemove(folderId, out _);
        if (File.Exists(PathFor(folderId)))
            File.Delete(PathFor(folderId));
        return Task.CompletedTask;
    }

    internal async Task<Loaded?> OpenAsync(string folderId, CancellationToken cancel)
    {
        if (_loaded.TryGetValue(folderId, out var ready)) return ready;
        if (!File.Exists(PathFor(folderId))) return null;

        var index = await VersionedJson.ReadAsync<DriveIndex>(PathFor(folderId), cancel);
        if (index.FolderId != folderId || index.Files.Any(f => f is null || !DriveLink.IsId(f.Id)) || index.Files.DistinctBy(f => f.Id).Count() != index.Files.Count)
            throw new SavedFileException("This file is damaged and can't be read.");

        return _loaded.GetOrAdd(folderId, await PrepareAsync(index, cancel));
    }

    private static Task<Loaded> PrepareAsync(DriveIndex index, CancellationToken cancel) =>
        Task.Run(() => new Loaded(index, new ArtNameIndex(index.Files), index.Files.ToDictionary(f => f.Id)), cancel);

    // A folder that can't be read just now shouldn't make its art look deleted.
    private static DriveIndex KeepUnreadable(DriveIndex before, DriveIndex now)
    {
        if (now.UnreadableFolders.Count == 0) return now;
        var known = now.Files.Select(f => f.Id).ToHashSet();
        var kept = before.Files.Where(f => !known.Contains(f.Id) && now.UnreadableFolders.Any(u =>
            f.Folder == u || f.Folder.StartsWith(u + DriveFile.FolderSeparator, StringComparison.Ordinal)));
        return now with { Files = [.. now.Files, .. kept] };
    }

    private string PathFor(string folderId) => DriveLink.IsId(folderId)
        ? Path.Combine(folder, folderId + ".json")
        : throw new ArgumentException("That is not a Drive folder ID.", nameof(folderId));
}

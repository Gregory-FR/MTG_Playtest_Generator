using System.Text.RegularExpressions;

namespace Playtest.Core.Drives;

public enum DriveFileKind { Image, Other }

/// <param name="Folder">Its path inside the Drive, such as "Lands / Basics". Empty at the top.</param>
/// <param name="Preview">Google's address for a small picture, if any.</param>
public sealed record DriveFile(string Id, string Name, string Folder, DriveFileKind Kind, string? Preview = null)
{
    public const string FolderSeparator = " / ";

    public string FolderName => Folder[(Folder.LastIndexOf(FolderSeparator, StringComparison.Ordinal) is var i and >= 0 ? i + FolderSeparator.Length : 0)..];
}

public sealed partial record DriveIndex(string FolderId, string Name, DateTimeOffset CheckedAt)
{
    public IReadOnlyList<DriveFile> Files { get; init; } = [];

    /// <summary>Their names start with "!", which is how artists mark templates.</summary>
    public int SkippedFolders { get; init; }

    /// <summary>Private or gone.</summary>
    public IReadOnlyList<string> UnreadableFolders { get; init; } = [];

    /// <summary>The Drive was too big to list completely.</summary>
    public bool StoppedEarly { get; init; }

    /// <summary>Why the latest check failed, or null. The files are then from the last one that worked.</summary>
    public string? Problem { get; init; }

    public IEnumerable<DriveFile> Usable => Files.Where(f => f.Kind == DriveFileKind.Image);
    public IEnumerable<DriveFile> Skipped => Files.Where(f => f.Kind != DriveFileKind.Image);

    /// <summary>Whole words only, or a card called "Unlicensed" would count.</summary>
    public IEnumerable<DriveFile> OwnersNotes => Files.Where(f => NotePattern().IsMatch(f.Name));

    [GeneratedRegex(@"(?<![a-z])(?:read[ _-]?me|licen[cs]e)(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotePattern();
}

/// <summary>Counts usable images only.</summary>
public sealed record DriveChanges(IReadOnlyList<DriveFile> Added, IReadOnlyList<DriveFile> Removed, IReadOnlyList<DriveFile> Renamed)
{
    public bool IsEmpty => Added.Count + Removed.Count + Renamed.Count == 0;

    public static DriveChanges Between(DriveIndex before, DriveIndex after)
    {
        var old = before.Usable.ToDictionary(f => f.Id);
        var now = after.Usable.ToDictionary(f => f.Id);
        return new(
            [.. now.Values.Where(f => !old.ContainsKey(f.Id))],
            [.. old.Values.Where(f => !now.ContainsKey(f.Id))],
            [.. now.Values.Where(f => old.TryGetValue(f.Id, out var was) && (was.Name, was.Folder) != (f.Name, f.Folder))]);
    }
}

public readonly record struct DriveProgress(int Folders, int Files);

public interface IDriveSources
{
    /// <summary>Saves nothing.</summary>
    /// <exception cref="Cards.OutsideServiceException">It can't be reached or isn't public.</exception>
    Task<DriveIndex> ReadAsync(string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default);

    Task SaveAsync(DriveIndex index, CancellationToken cancel = default);

    /// <summary>Null if there is no saved list.</summary>
    /// <exception cref="Projects.SavedFileException">The saved list is damaged.</exception>
    Task<DriveIndex?> LoadAsync(string folderId, CancellationToken cancel = default);

    /// <summary>Saves the new list. If the check fails, the old one is kept and marked.</summary>
    /// <exception cref="Cards.OutsideServiceException">It can't be reached or isn't public.</exception>
    Task<(DriveIndex Index, DriveChanges Changes)> CheckAsync(
        string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default);

    /// <summary>Images already in the library stay.</summary>
    Task ForgetAsync(string folderId, CancellationToken cancel = default);
}

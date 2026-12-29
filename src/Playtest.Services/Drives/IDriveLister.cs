namespace Playtest.Services.Drives;

public enum DriveEntryKind { Folder, File, GoogleDocument }

public sealed record DriveEntry(string Id, string Name, DriveEntryKind Kind, string? Preview = null);

public sealed record DriveFolder(string Name, IReadOnlyList<DriveEntry> Entries);

/// <summary>Lets Google's official service replace the page reader.</summary>
public interface IDriveLister
{
    /// <summary>Null if the folder is private or gone.</summary>
    /// <exception cref="Core.Cards.OutsideServiceException">Google can't be reached, or its answer makes no sense.</exception>
    Task<DriveFolder?> ListAsync(string folderId, CancellationToken cancel = default);
}

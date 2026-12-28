namespace Playtest.Services.Drives;

public enum DriveEntryKind { Folder, File, GoogleDocument }

public sealed record DriveEntry(string Id, string Name, DriveEntryKind Kind, string? Preview = null);

/// <summary>What is directly inside one folder.</summary>
public sealed record DriveFolder(string Name, IReadOnlyList<DriveEntry> Entries);

/// <summary>Lists one public Drive folder. Kept separate so Google's official service can replace the page reader.</summary>
public interface IDriveLister
{
    /// <summary>Returns null if the folder is private or gone.</summary>
    /// <exception cref="Core.Cards.OutsideServiceException">Google Drive can't be reached or its answer makes no sense.</exception>
    Task<DriveFolder?> ListAsync(string folderId, CancellationToken cancel = default);
}

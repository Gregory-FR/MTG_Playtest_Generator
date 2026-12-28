namespace Playtest.Core.Projects;

/// <param name="Problem">Why it can't be opened, or null if it is fine.</param>
public sealed record ProjectSummary(Guid Id, string Name, int CardCount, DateTimeOffset SavedAt, string? Problem = null);

/// <summary>A saved file could not be used. The message is written for the person using the app.</summary>
public sealed class SavedFileException(string message, Exception? inner = null) : Exception(message, inner);

public interface IProjectStore
{
    /// <summary>Newest first. Damaged files are listed with their problem, never hidden.</summary>
    Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancel = default);

    /// <exception cref="SavedFileException">Missing, damaged or made by a newer version of the app.</exception>
    Task<Project> LoadAsync(Guid id, CancellationToken cancel = default);

    /// <summary>Saves the project and discards any recovery copy.</summary>
    Task SaveAsync(Project project, CancellationToken cancel = default);

    /// <summary>Saves a separate copy. The open project's recovery copy is kept.</summary>
    Task SaveCopyAsync(Project original, string name, CancellationToken cancel = default);

    Task DeleteAsync(Guid id, CancellationToken cancel = default);

    /// <summary>Keeps unsaved changes safe without touching the saved project.</summary>
    Task SaveRecoveryAsync(Project project, CancellationToken cancel = default);

    /// <summary>The most recent unsaved changes left by a crash, or null.</summary>
    Task<Project?> LoadRecoveryAsync(CancellationToken cancel = default);

    Task DiscardRecoveryAsync(CancellationToken cancel = default);
}

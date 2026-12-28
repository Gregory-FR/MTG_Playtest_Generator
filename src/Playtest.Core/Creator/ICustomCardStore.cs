namespace Playtest.Core.Creator;

/// <param name="Problem">Why it can't be opened, or null if it is fine.</param>
public sealed record CustomCardSummary(Guid Id, string Name, string TypeLine, DateTimeOffset SavedAt, string? Problem = null);

/// <summary>The app's own library of cards made in it. Projects never depend on it.</summary>
public interface ICustomCardStore
{
    /// <summary>Newest first. Damaged files are listed with their problem, never hidden.</summary>
    Task<IReadOnlyList<CustomCardSummary>> ListAsync(CancellationToken cancel = default);

    /// <exception cref="Projects.SavedFileException">Missing, damaged or made by a newer version of the app.</exception>
    Task<CustomCard> LoadAsync(Guid id, CancellationToken cancel = default);

    Task SaveAsync(CustomCard card, CancellationToken cancel = default);

    Task DeleteAsync(Guid id, CancellationToken cancel = default);
}

using Playtest.Core.Projects;

namespace Playtest.Core.Cards;

/// <param name="Art">Has no library keys until fetched.</param>
/// <param name="Style">An artist, or a style like "Borderless".</param>
public sealed record ArtOption(ArtRef Art, string Style, string Source)
{
    /// <summary>At card size. Null if unknown.</summary>
    public int? Dpi { get; init; }

    /// <summary>More about it, such as the artist or the file's name.</summary>
    public string? Details { get; init; }

    /// <summary>Choosing it opens the card editor.</summary>
    public bool NeedsFrame { get; init; }
}

public interface IArtFinder
{
    /// <summary>Lower numbers are listed first.</summary>
    int Order { get; }

    /// <summary>This finder can fetch the art.</summary>
    bool Handles(ArtRef art);

    Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default);

    /// <summary>The same as it would be offered, or null if it isn't known any more.</summary>
    Task<ArtOption?> DescribeAsync(ArtRef art, CancellationToken cancel = default) => Task.FromResult<ArtOption?>(null);

    /// <summary>Returns the art with <see cref="ArtRef.PreviewKey"/> filled in.</summary>
    /// <exception cref="OutsideServiceException">The service can't be reached.</exception>
    /// <exception cref="Images.ImageRejectedException">The image failed a safety check.</exception>
    Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default);

    /// <summary>Returns the art with <see cref="ArtRef.LibraryKey"/> filled in.</summary>
    /// <exception cref="OutsideServiceException">The service can't be reached.</exception>
    /// <exception cref="Images.ImageRejectedException">The image failed a safety check.</exception>
    Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default);
}

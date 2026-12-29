using Playtest.Core.Projects;

namespace Playtest.Core.Cards;

/// <summary>One choice of art for a card.</summary>
/// <param name="Art">What the card will use if this is chosen. It has no library keys until fetched.</param>
/// <param name="Style">Such as an artist, or a style like "Borderless".</param>
/// <param name="Source">Where it comes from, such as the name of a Drive.</param>
public sealed record ArtOption(ArtRef Art, string Style, string Source)
{
    /// <summary>Print sharpness at card size, when known.</summary>
    public int? Dpi { get; init; }

    /// <summary>Art without a frame. Choosing it opens the card creator.</summary>
    public bool NeedsFrame { get; init; }
}

/// <summary>
/// Somewhere alternate art can come from. The app asks every registered finder, so a card
/// always shows all art from all sources.
/// </summary>
public interface IArtFinder
{
    /// <summary>Lower numbers are listed first.</summary>
    int Order { get; }

    /// <summary>True if this finder supplied the art, so it knows how to fetch it.</summary>
    bool Handles(ArtRef art);

    Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default);

    /// <summary>The same, for a finder whose choices depend on the art the card has now.</summary>
    Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, ArtRef? current, CancellationToken cancel = default) => FindAsync(cardName, cancel);

    /// <summary>Returns the same art with <see cref="ArtRef.PreviewKey"/> filled in.</summary>
    /// <exception cref="OutsideServiceException">The service can't be reached.</exception>
    /// <exception cref="Images.ImageRejectedException">The image failed a safety check.</exception>
    Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default);

    /// <summary>Returns the same art with <see cref="ArtRef.LibraryKey"/> filled in. Only called when asked for.</summary>
    /// <exception cref="OutsideServiceException">The service can't be reached.</exception>
    /// <exception cref="Images.ImageRejectedException">The image failed a safety check.</exception>
    Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default);
}

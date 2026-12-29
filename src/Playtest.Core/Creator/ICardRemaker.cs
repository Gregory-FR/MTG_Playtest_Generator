using Playtest.Core.Projects;

namespace Playtest.Core.Creator;

/// <summary>Makes a real card again with other art. All of these throw <see cref="Cards.OutsideServiceException"/> when it can't be done.</summary>
public interface ICardRemaker
{
    /// <summary>The card with its art over the whole card. Plain backgrounds are carried on; other art is enlarged to fit.</summary>
    /// <param name="current">What the card has now, which decides whose art is used.</param>
    Task<ArtRef> FullArtAsync(string cardName, ArtRef? current, CancellationToken cancel = default);

    /// <summary>The card around another picture. It keeps a real frame it was given earlier, and is full art otherwise.</summary>
    /// <param name="picture">The picture's key in the image library.</param>
    Task<ArtRef> WithPictureAsync(string cardName, ArtRef? current, string picture, CancellationToken cancel = default);

    /// <summary>The card as something that can be edited: its text, art and frame.</summary>
    Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default);
}

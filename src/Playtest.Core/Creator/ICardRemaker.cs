using Playtest.Core.Projects;

namespace Playtest.Core.Creator;

/// <summary>All of these throw <see cref="Cards.OutsideServiceException"/> when it can't be done.</summary>
public interface ICardRemaker
{
    /// <summary>Plain backgrounds are carried on; other art is enlarged to fit.</summary>
    /// <param name="current">What the card has now, which decides whose art is used.</param>
    Task<ArtRef> FullArtAsync(string cardName, ArtRef? current, CancellationToken cancel = default);

    /// <summary>Keeps a real frame the card was given earlier, and is full art otherwise.</summary>
    /// <param name="picture">Its key in the image library.</param>
    Task<ArtRef> WithPictureAsync(string cardName, ArtRef? current, string picture, CancellationToken cancel = default);

    /// <summary>The same frame with its art moved. Null puts the art where the app would.</summary>
    ArtRef WithCrop(ArtRef frame, ArtCrop? crop);

    Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default);
}

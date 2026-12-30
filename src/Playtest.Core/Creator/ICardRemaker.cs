using Playtest.Core.Projects;

namespace Playtest.Core.Creator;

public interface ICardRemaker
{
    /// <summary>A card's text and art, ready to be edited.</summary>
    /// <param name="current">What the card has now, which decides its frame and whose art is used.</param>
    /// <exception cref="Cards.OutsideServiceException">There is no such card, or it can't be fetched.</exception>
    Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default);
}

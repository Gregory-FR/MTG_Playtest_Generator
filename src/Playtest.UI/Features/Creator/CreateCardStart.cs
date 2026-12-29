using Playtest.Core.Creator;
using Playtest.Core.Projects;

namespace Playtest.UI.Features.Creator;

/// <summary>What the card creator opens with. Everything is optional.</summary>
public sealed record CreateCardStart
{
    public string? CardName { get; init; }
    public string? Nickname { get; init; }

    /// <summary>A whole card to go on with. The name, nickname and art below are then left out.</summary>
    public CustomCard? Card { get; init; }

    /// <summary>A real card to look up and fill in straight away.</summary>
    public string? RealCardName { get; init; }

    /// <summary>Art to put in the frame. It may only have a small preview copy at first.</summary>
    public ArtRef? Art { get; init; }

    /// <summary>A card in the project that the finished card takes the place of.</summary>
    public Guid? ReplaceCardId { get; init; }

    /// <summary>Every copy of that card is replaced too.</summary>
    public bool ReplaceAllCopies { get; init; }
}

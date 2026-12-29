using Playtest.Core.Creator;
using Playtest.Core.Projects;

namespace Playtest.UI.Features.Creator;

public sealed record CreateCardStart
{
    public string? CardName { get; init; }
    public string? Nickname { get; init; }

    /// <summary>A card to go on with, instead of the names and art here.</summary>
    public CustomCard? Card { get; init; }

    /// <summary>Looked up and filled in straight away.</summary>
    public string? RealCardName { get; init; }

    /// <summary>May only have a small preview at first.</summary>
    public ArtRef? Art { get; init; }

    public Guid? ReplaceCardId { get; init; }

    public bool ReplaceAllCopies { get; init; }
}

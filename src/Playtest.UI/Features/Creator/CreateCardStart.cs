using Playtest.Core.Projects;

namespace Playtest.UI.Features.Creator;

public sealed record CreateCardStart
{
    /// <summary>The card on the sheet to edit, or null to make a new one.</summary>
    public CardEntry? Card { get; init; }

    public bool AllCopies { get; init; }

    /// <summary>Put on the card straight away, in place of its art.</summary>
    public Func<Task<Stream>>? Picture { get; init; }
    public string? PictureName { get; init; }
}

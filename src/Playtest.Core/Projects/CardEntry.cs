namespace Playtest.Core.Projects;

/// <summary>One physical card. Four copies are four entries, so each can have its own art.</summary>
public sealed record CardEntry(Guid Id, string Name)
{
    /// <summary>Shown as the title when set, with the real name below it.</summary>
    public string? Nickname { get; init; }

    /// <summary>Null until art has been chosen.</summary>
    public ArtRef? Art { get; init; }

    /// <summary>Reserved for a different back on this card. Null means the project's shared back.</summary>
    public ArtRef? Back { get; init; }
}

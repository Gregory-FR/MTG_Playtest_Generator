namespace Playtest.Core.Projects;

/// <summary>One physical card: four copies are four entries, so each can have its own art.</summary>
public sealed record CardEntry(Guid Id, string Name)
{
    /// <summary>Shown as the title, with the real name below it.</summary>
    public string? Nickname { get; init; }

    public ArtRef? Art { get; init; }

    /// <summary>Reserved. Null means the project's shared back.</summary>
    public ArtRef? Back { get; init; }
}

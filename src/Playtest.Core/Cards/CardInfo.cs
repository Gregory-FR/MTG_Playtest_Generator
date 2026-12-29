using System.Collections.Immutable;

namespace Playtest.Core.Cards;

/// <summary>One printed face. Most cards have one; double-faced cards have two.</summary>
public sealed record CardFace(string Name, string ManaCost, string TypeLine, string RulesText)
{
    public string? FlavorText { get; init; }
    public string? Power { get; init; }
    public string? Toughness { get; init; }
    public string? Loyalty { get; init; }
    public string? Defense { get; init; }
}

/// <summary>A real card's text, looked up by name.</summary>
public sealed record CardInfo(string Name, ImmutableList<CardFace> Faces)
{
    /// <summary>Colour letters from W, U, B, R and G. Empty for colourless.</summary>
    public string Colors { get; init; } = "";

    /// <summary>The usual printing's set and rarity, such as fic-m. Empty if it has none, and null if it was never asked for.</summary>
    public string? SetSymbol { get; init; }

    /// <summary>True when the second face is printed on the back of the card.</summary>
    public bool IsDoubleFaced { get; init; }
}

/// <param name="Found">Keyed by the name that was asked for, ignoring case.</param>
/// <param name="NotFound">Every name that matched nothing, exactly as asked. Never dropped silently.</param>
public sealed record CardLookup(IReadOnlyDictionary<string, CardInfo> Found, IReadOnlyList<string> NotFound);

/// <summary>Looks up real cards' text.</summary>
public interface ICardDatabase
{
    /// <exception cref="OutsideServiceException">The service can't be reached.</exception>
    Task<CardLookup> FindAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default);
}

/// <summary>A website the app relies on didn't answer. The message is written for the person using the app.</summary>
public sealed class OutsideServiceException(string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>True if the app stopped itself, because the address wasn't one it may contact.</summary>
    public bool WasBlocked { get; init; }
}

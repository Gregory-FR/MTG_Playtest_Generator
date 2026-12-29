using System.Collections.Immutable;

namespace Playtest.Core.Cards;

public sealed record CardFace(string Name, string ManaCost, string TypeLine, string RulesText)
{
    public string? FlavorText { get; init; }
    public string? Power { get; init; }
    public string? Toughness { get; init; }
    public string? Loyalty { get; init; }
    public string? Defense { get; init; }
}

public sealed record CardInfo(string Name, ImmutableList<CardFace> Faces)
{
    /// <summary>From WUBRG. Empty for colourless.</summary>
    public string Colors { get; init; } = "";

    /// <summary>Such as fic-m. Empty if it has none, null if never asked for.</summary>
    public string? SetSymbol { get; init; }

    /// <summary>False for a split card, which has both faces on one side.</summary>
    public bool IsDoubleFaced { get; init; }
}

/// <param name="Found">Keyed by the name asked for, ignoring case.</param>
/// <param name="NotFound">Exactly as asked.</param>
public sealed record CardLookup(IReadOnlyDictionary<string, CardInfo> Found, IReadOnlyList<string> NotFound);

public interface ICardDatabase
{
    /// <exception cref="OutsideServiceException">The service can't be reached.</exception>
    Task<CardLookup> FindAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default);
}

/// <summary>The message is shown to the person.</summary>
public sealed class OutsideServiceException(string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>The app itself refused, as it may not contact that address.</summary>
    public bool WasBlocked { get; init; }
}

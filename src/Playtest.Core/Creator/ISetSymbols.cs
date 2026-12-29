using Playtest.Core.Projects;

namespace Playtest.Core.Creator;

/// <summary>A card holds the code with a rarity letter, such as khm-m.</summary>
/// <param name="Names">Every set that wears it, for searching.</param>
public sealed record SetSymbolChoice(string Code, string Name, string Names);

public interface ISetSymbols
{
    /// <summary>Newest set first.</summary>
    /// <exception cref="Cards.OutsideServiceException">The list can't be had just now.</exception>
    Task<IReadOnlyList<SetSymbolChoice>> ListAsync(CancellationToken cancel = default);

    /// <summary>The symbol a printing really wears: a promo set, for one, mostly wears another set's.</summary>
    /// <param name="printed">The printing's own set and rarity.</param>
    Task<string> ForAsync(string printed, CancellationToken cancel = default);

    /// <summary>Of the very printing this art shows, or null if the art doesn't tell.</summary>
    Task<string?> OfArtAsync(ArtRef art, CancellationToken cancel = default);
}

public static class SetRarity
{
    public static IReadOnlyList<(string Letter, string Name)> All { get; } = [("c", "Common"), ("u", "Uncommon"), ("r", "Rare"), ("m", "Mythic"), ("s", "Special")];

    /// <summary>Both are empty when there is none.</summary>
    public static (string Set, string Rarity) Split(string symbol) => symbol.Split('-') is [{ Length: > 0 } set, { Length: > 0 } rarity] ? (set, rarity) : ("", "");
}

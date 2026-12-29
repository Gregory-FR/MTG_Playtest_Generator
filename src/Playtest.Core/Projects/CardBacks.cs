namespace Playtest.Core.Projects;

/// <summary>The card backs to choose from: the real Magic one, and some of our own.</summary>
public static class CardBacks
{
    /// <summary>What new projects start with. Its picture isn't part of the app, but is fetched from Scryfall when first needed.</summary>
    public static ArtRef Magic { get; } = new(ArtKind.Scryfall, "https://cards.scryfall.io/back.png https://cards.scryfall.io/back.png", "Magic back");

    public static ArtRef Facets { get; } = new(ArtKind.BuiltIn, "facets-back", "Facets");
    public static ArtRef Waves { get; } = new(ArtKind.BuiltIn, "waves-back", "Waves");
    public static ArtRef Star { get; } = new(ArtKind.BuiltIn, "star-back", "Star");

    /// <summary>Our own designs, drawn in code.</summary>
    public static IReadOnlyList<ArtRef> BuiltIn { get; } = [ArtRef.PlainBack, Facets, Waves, Star];

    public static bool IsBuiltIn(ArtRef art) =>
        art.Kind == ArtKind.BuiltIn && BuiltIn.Any(b => b.Key == art.Key);
}

namespace Playtest.Core.Projects;

public static class CardBacks
{
    /// <summary>Not part of the app: fetched from Scryfall when first needed.</summary>
    public static ArtRef Magic { get; } = new(ArtKind.Scryfall, "https://cards.scryfall.io/back.png https://cards.scryfall.io/back.png", "Magic back");

    public static ArtRef Facets { get; } = new(ArtKind.BuiltIn, "facets-back", "Facets");
    public static ArtRef Waves { get; } = new(ArtKind.BuiltIn, "waves-back", "Waves");
    public static ArtRef Star { get; } = new(ArtKind.BuiltIn, "star-back", "Star");

    public static IReadOnlyList<ArtRef> BuiltIn { get; } = [ArtRef.PlainBack, Facets, Waves, Star];

    public static bool IsBuiltIn(ArtRef art) =>
        art.Kind == ArtKind.BuiltIn && BuiltIn.Any(b => b.Key == art.Key);
}

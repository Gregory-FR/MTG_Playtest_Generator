namespace Playtest.Core.Projects;

/// <summary>The card backs that come with the app. All are our own designs, drawn in code.</summary>
public static class CardBacks
{
    public static ArtRef Facets { get; } = new(ArtKind.BuiltIn, "facets-back", "Facets");
    public static ArtRef Waves { get; } = new(ArtKind.BuiltIn, "waves-back", "Waves");
    public static ArtRef Star { get; } = new(ArtKind.BuiltIn, "star-back", "Star");

    public static IReadOnlyList<ArtRef> BuiltIn { get; } = [ArtRef.PlainBack, Facets, Waves, Star];

    public static bool IsBuiltIn(ArtRef art) =>
        art.Kind == ArtKind.BuiltIn && BuiltIn.Any(b => b.Key == art.Key);
}

namespace Playtest.Core.Creator;

/// <summary>The colour theme of a card's frame.</summary>
public enum CardColour { White, Blue, Black, Red, Green, Gold, Colourless, Artifact, Land }

public static class CardColours
{
    /// <summary>The theme a face uses: the one chosen, or the one its mana cost and type suggest.</summary>
    public static CardColour For(CustomFace face)
    {
        if (face.Colour is { } chosen)
            return chosen;
        if (HasType(face, "Land"))
            return CardColour.Land;
        return ManaText.ColoursIn(face.ManaCost) switch
        {
            "" => HasType(face, "Artifact") ? CardColour.Artifact : CardColour.Colourless,
            { Length: 1 } one => FromLetters(one),
            _ => CardColour.Gold,
        };
    }

    /// <param name="letters">Letters from W, U, B, R and G.</param>
    public static CardColour FromLetters(string letters) => letters switch
    {
        "" => CardColour.Colourless,
        "W" => CardColour.White,
        "U" => CardColour.Blue,
        "B" => CardColour.Black,
        "R" => CardColour.Red,
        "G" => CardColour.Green,
        _ => CardColour.Gold,
    };

    internal static bool HasType(CustomFace face, string type) =>
        face.TypeLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(type, StringComparer.OrdinalIgnoreCase);
}

namespace Playtest.Core.Creator;

public enum CardColour { White, Blue, Black, Red, Green, Gold, Colourless, Artifact, Land }

public static class CardColours
{
    /// <summary>The one chosen, or else what the mana cost and type suggest.</summary>
    public static CardColour For(CustomFace face)
    {
        if (face.Colour is { } chosen)
            return chosen;
        if (face.Is("Land"))
            return CardColour.Land;
        return ManaText.ColoursIn(face.ManaCost) switch
        {
            "" => face.Is("Artifact") ? CardColour.Artifact : CardColour.Colourless,
            { Length: 1 } one => FromLetters(one),
            _ => CardColour.Gold,
        };
    }

    /// <param name="letters">From WUBRG.</param>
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
}

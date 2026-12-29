using Playtest.Core.Cards;

namespace Playtest.Core.Creator;

/// <summary>Fills in a custom card from a real one. Everything stays editable afterwards.</summary>
public static class RealCards
{
    /// <summary>The same card with the real card's text. Art, artist and any nickname are kept.</summary>
    public static CustomCard StartFrom(this CustomCard card, CardInfo real)
    {
        if (real.Faces.IsEmpty)
            return card with { Front = card.Front with { Name = real.Name } };

        // A split card or an adventure has two faces printed on one side, so both go on the front.
        var others = real.IsDoubleFaced ? [] : real.Faces.Skip(1).ToArray();
        var front = Fill(card.Front, real.Faces[0], real.IsDoubleFaced ? null : real.Colors) with
        {
            Name = others.Length > 0 ? real.Name : real.Faces[0].Name,
        };
        foreach (var other in others)
            front = front with { RulesText = $"{front.RulesText}\n{other.Name} {other.ManaCost} ({other.TypeLine})\n{other.RulesText}".Trim() };

        var symbol = real.SetSymbol ?? "";
        return card with
        {
            Front = front with { SetSymbol = symbol },
            Back = real.IsDoubleFaced && real.Faces.Count > 1 ? Fill(card.Back ?? new CustomFace(), real.Faces[1], null) with { SetSymbol = symbol } : null,
        };
    }

    private static CustomFace Fill(CustomFace face, CardFace real, string? colours)
    {
        var filled = face with
        {
            Name = real.Name,
            ManaCost = real.ManaCost,
            TypeLine = real.TypeLine,
            RulesText = real.RulesText,
            FlavorText = real.FlavorText ?? "",
            Power = real.Power ?? "",
            Toughness = real.Toughness ?? "",
            Loyalty = real.Loyalty ?? "",
            Defense = real.Defense ?? "",
            Colour = null,
        };
        filled = filled with { Style = FrameStyleIds.For(filled) };

        // Some cards have a colour but no mana cost to read it from.
        return colours is { Length: > 0 } && CardColours.For(filled) is (CardColour.Colourless or CardColour.Artifact)
            ? filled with { Colour = CardColours.FromLetters(colours) }
            : filled;
    }
}

using System.Collections.Immutable;
using System.Text.Json;
using Playtest.Core.Cards;

namespace Playtest.Services.Scryfall;

/// <summary>Turns Scryfall's description of a card into ours.</summary>
internal static class ScryfallJson
{
    public static CardInfo ReadCard(JsonElement card)
    {
        var faces = Faces(card).Select(ReadFace).ToImmutableList();
        return new CardInfo(Text(card, "name") ?? faces[0].Name, faces)
        {
            Colors = ReadColors(card),
            SetSymbol = SetSymbol(card),
            IsDoubleFaced = faces.Count > 1 &&
                Text(card, "layout") is "transform" or "modal_dfc" or "double_faced_token" or "reversible_card",
        };
    }

    /// <summary>The printing's set and rarity letter, or empty.</summary>
    public static string SetSymbol(JsonElement card)
    {
        var rarity = Text(card, "rarity") switch { "common" => "c", "uncommon" => "u", "rare" => "r", "mythic" => "m", _ => "s" };
        // Until Exodus, in June 1998, every symbol was printed in black.
        if (string.CompareOrdinal(Text(card, "released_at") ?? "2", "1998-06") < 0) rarity = "c";
        return Text(card, "set") is { } set ? $"{set}-{rarity}" : "";
    }

    /// <summary>The printed faces, or the card itself when it has only one.</summary>
    public static IReadOnlyList<JsonElement> Faces(JsonElement card) =>
        card.TryGetProperty("card_faces", out var faces) && faces.ValueKind == JsonValueKind.Array && faces.GetArrayLength() > 0
            ? [.. faces.EnumerateArray()]
            : [card];

    /// <summary>The face with this name, or else the first.</summary>
    public static JsonElement FaceNamed(JsonElement card, string name)
    {
        var (asked, faces) = (CardNames.Key(name), Faces(card));
        return faces.FirstOrDefault(f => CardNames.Key(Text(f, "name") ?? "") == asked, faces[0]);
    }

    /// <summary>A face's picture in every size, or null. Double-faced cards have pictures of each side. Others have them on the card itself.</summary>
    public static JsonElement? Images(JsonElement card, JsonElement face) =>
        (face.TryGetProperty("image_uris", out var sizes) || card.TryGetProperty("image_uris", out sizes)) && sizes.ValueKind == JsonValueKind.Object ? sizes : null;

    public static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static CardFace ReadFace(JsonElement face) => new(
        Text(face, "name") ?? throw new JsonException("A card has no name."),
        Text(face, "mana_cost") ?? "", Text(face, "type_line") ?? "", Text(face, "oracle_text") ?? "")
    {
        FlavorText = Text(face, "flavor_text"),
        Power = Text(face, "power"),
        Toughness = Text(face, "toughness"),
        Loyalty = Text(face, "loyalty"),
        Defense = Text(face, "defense"),
    };

    // Double-faced cards list colours on each face rather than on the card.
    private static string ReadColors(JsonElement card)
    {
        var found = Faces(card).Prepend(card)
            .Where(e => e.TryGetProperty("colors", out var c) && c.ValueKind == JsonValueKind.Array)
            .SelectMany(e => e.GetProperty("colors").EnumerateArray())
            .Select(c => c.GetString())
            .ToHashSet();
        return string.Concat("WUBRG".Where(c => found.Contains(c.ToString())));
    }
}

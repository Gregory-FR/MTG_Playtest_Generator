using System.Text.RegularExpressions;
using Playtest.Core.Creator;

namespace Playtest.Rendering.Creator.Real;

/// <summary>What a face's frame has to show, worked out the way real cards do it.</summary>
/// <param name="Colours">Letters from w, u, b, r and g in printed order, or "m" for gold with no particular colours.</param>
internal sealed partial record RealLook(string Colours, bool IsLand, bool IsArtifact, bool IsVehicle, bool IsLegendary)
{
    // A pair is printed in the order that goes the short way round the colour wheel.
    private static readonly Dictionary<string, string> Pairs = new() { ["wr"] = "rw", ["wg"] = "gw", ["ug"] = "gu" };

    public static RealLook For(CustomFace face)
    {
        var types = face.TypeLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var isLand = types.Contains("Land") || (face.Colour ?? CardColours.For(face)) == CardColour.Land;
        var fromCost = ManaText.ColoursIn(face.ManaCost);
        var colours = face.Colour switch
        {
            CardColour.White => "W",
            CardColour.Blue => "U",
            CardColour.Black => "B",
            CardColour.Red => "R",
            CardColour.Green => "G",
            CardColour.Gold => fromCost.Length > 1 ? fromCost : "M",
            CardColour.Colourless or CardColour.Artifact => "",
            _ => isLand ? OfLand(face, types) : fromCost,
        };
        colours = colours.Length > 2 ? "m" : colours.ToLowerInvariant();
        return new RealLook(Pairs.GetValueOrDefault(colours, colours), isLand,
            types.Contains("Artifact") || face.Colour == CardColour.Artifact, types.Contains("Vehicle"), types.Contains("Legendary"));
    }

    /// <summary>The colours of mana a land makes, from its basic types and its "Add" abilities.</summary>
    private static string OfLand(CustomFace face, HashSet<string> types)
    {
        var made = AddsMana().Matches(face.RulesText).Select(m => m.Value).ToArray();
        if (made.Any(m => m.Contains("any color", StringComparison.OrdinalIgnoreCase))) return "M";
        return string.Concat(new[] { ('W', "Plains"), ('U', "Island"), ('B', "Swamp"), ('R', "Mountain"), ('G', "Forest") }
            .Where(c => types.Contains(c.Item2) || made.Any(m => Symbols(m).Any(s => s.Split('/').Contains($"{c.Item1}")))).Select(c => c.Item1));
    }

    /// <summary>The codes of every symbol in a text.</summary>
    public static IEnumerable<string> Symbols(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (ManaText.SymbolAt(text, i) is { } symbol)
                yield return symbol.Code;
        }
    }

    [GeneratedRegex(@"\badds?\b[^.]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddsMana();
}

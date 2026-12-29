using System.Text.RegularExpressions;
using Playtest.Core.Creator;

namespace Playtest.Rendering.Creator;

/// <summary>Turns a face's text into the rows its frame shows.</summary>
internal static partial class TextRows
{
    public static IReadOnlyList<TextRow> For(CustomFace face, BadgeKind badges)
    {
        var rows = new List<TextRow>();
        foreach (var line in Lines(face.RulesText))
        {
            var match = badges switch
            {
                BadgeKind.Loyalty => LoyaltyLine().Match(line),
                BadgeKind.Chapter => ChapterLine().Match(line),
                _ => Match.Empty,
            };
            if (match.Success)
                rows.Add(new TextRow(match.Groups["badge"].Value.Replace('-', '−').Replace('–', '−'), [match.Groups["text"].Value]));
            else if (badges != BadgeKind.None && rows is [.., { Badge: null }])
                rows[^1] = rows[^1] with { Paragraphs = [.. rows[^1].Paragraphs, line] };
            else if (badges == BadgeKind.None && rows.Count > 0)
                rows[0] = rows[0] with { Paragraphs = [.. rows[0].Paragraphs, line] };
            else
                rows.Add(new TextRow(null, [line]));
        }
        var flavor = Lines(face.FlavorText);
        if (flavor.Length > 0)
            rows.Add(new TextRow(null, flavor) { IsFlavor = true });
        return rows;
    }

    /// <summary>Straight quote marks as printed ones: opening after a space, bracket or dash, closing elsewhere.</summary>
    public static string Curl(string text) => OpeningQuote().Replace(text, m => m.Value == "\"" ? "“" : "‘").Replace('"', '”').Replace('\'', '’');

    [GeneratedRegex(@"(?<=\A|[\s(\[—“])[""'](?=\S)", RegexOptions.CultureInvariant)]
    private static partial Regex OpeningQuote();

    private static string[] Lines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // Such as "+1: Draw a card." or "[−3]: ...", with any of the dashes people type.
    [GeneratedRegex(@"\A\[?(?<badge>[+\-−–]?(\d{1,3}|X))\]?\s*:\s*(?<text>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoyaltyLine();

    // Such as "I, II — Draw a card."
    [GeneratedRegex(@"\A(?<badge>[IVX]+(,\s*[IVX]+)*)\s*[—–:-]\s*(?<text>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChapterLine();
}

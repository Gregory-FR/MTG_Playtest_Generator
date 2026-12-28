using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Playtest.Core.Drives;

/// <summary>What a file name says about the art, such as "Forest 2 (Full art).png".</summary>
/// <param name="CardName">Without brackets or version. The two halves of a split card are joined with " // ".</param>
/// <param name="Label">What the brackets say: a style or language in some Drives, an artist in others.</param>
/// <param name="Version">Tells apart several files for the same card.</param>
public sealed partial record ArtFileName(string CardName, string? Label, int? Version)
{
    private const string SplitJoin = " // ";

    /// <summary>The whole name, brackets included, for the few cards that really have brackets in their name.</summary>
    internal string Whole { get; private init; } = "";

    /// <summary>With its last number kept, for cards whose real name ends in one. Null if there was none.</summary>
    internal string? Numbered { get; private init; }

    public static bool IsUsableImage(string fileName) => ImageEnding().IsMatch(fileName);

    public static ArtFileName Parse(string fileName)
    {
        var whole = ImageEnding().Replace(fileName, "").Trim();
        var (name, labels) = SeparateBrackets(whole);
        name = Tidy(SplitMark().Replace(name, SplitJoin).Replace('_', ' '));
        int? version = null;

        foreach (var label in labels.ToArray())
        {
            if (BareVersion().Match(label) is not { Success: true } bare) continue;
            version = Number(bare);
            labels.Remove(label);
        }

        string? numbered = null;
        if (LastNumber().Match(name) is { Success: true } last)
        {
            (numbered, name) = (name, last.Groups["name"].Value);
            version = Number(last);
        }
        if (LanguageCode().Match(name) is { Success: true } language)
        {
            labels.Insert(0, language.Groups["code"].Value);
            name = language.Groups["name"].Value;
        }

        return new ArtFileName(name.Length > 0 ? name : whole, labels.Count > 0 ? string.Join(", ", labels) : null, version)
        {
            Whole = whole,
            Numbered = numbered,
        };
    }

    /// <summary>Splits "Fire // Ice", or a name with "&amp;", into its halves. Null when there is only one part.</summary>
    internal static string[]? Halves(string name, string mark) =>
        name.Split(mark, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 1 } parts ? parts : null;

    // Brackets are often left open or nested by mistake, so this counts them instead of looking for neat pairs.
    private static (string Outside, List<string> Labels) SeparateBrackets(string text)
    {
        var (outside, label, labels, depth) = (new StringBuilder(), new StringBuilder(), new List<string>(), 0);
        foreach (var c in text)
        {
            if (c is '(' or '[' or '{')
            {
                if (depth++ == 0) { outside.Append(' '); continue; }
            }
            else if (c is ')' or ']' or '}')
            {
                if (depth == 0) continue;
                if (--depth == 0) { Keep(); continue; }
            }
            (depth > 0 ? label : outside).Append(c);
        }
        Keep();
        return (outside.ToString(), labels);

        void Keep()
        {
            if (Tidy(label.ToString()) is { Length: > 0 } found) labels.Add(found);
            label.Clear();
        }
    }

    private static int Number(Match match) => int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture);

    private static string Tidy(string text) => Spaces().Replace(text, " ").Trim();

    [GeneratedRegex(@"\.(?:png|jpe?g|webp)\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImageEnding();

    [GeneratedRegex(@"\s+_+\s+|\s*[/／]+\s*")]
    private static partial Regex SplitMark();

    [GeneratedRegex(@"\A(?:v|ver|version)?\.?\s*(?<number>[0-9]{1,2})\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BareVersion();

    [GeneratedRegex(@"\A(?<name>.*\p{L}\S*)(?:\s+|\s*-\s*)(?:v|ver|version)?\.?\s*(?<number>[0-9]{1,2})\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LastNumber();

    [GeneratedRegex(@"\A(?<name>.*\S) (?<code>JP|EN)\z")]
    private static partial Regex LanguageCode();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

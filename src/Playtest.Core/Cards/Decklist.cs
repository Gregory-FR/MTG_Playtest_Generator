using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Playtest.Core.Projects;

namespace Playtest.Core.Cards;

public enum DeckSection { Deck, Commander, Sideboard, Maybeboard }

/// <param name="Line">Counted from 1, as in the pasted text.</param>
public sealed record DecklistCard(int Line, int Copies, string Name, DeckSection Section);

/// <summary>A line that wasn't understood. Always shown to the person, never dropped.</summary>
public sealed record DecklistProblem(int Line, string Text, string Reason);

/// <summary>A pasted decklist, in any of the usual formats.</summary>
public sealed partial record Decklist(ImmutableList<DecklistCard> Cards, ImmutableList<DecklistProblem> Problems)
{
    public const int MaxNameLength = 200;

    public static Decklist Parse(string text)
    {
        var cards = ImmutableList.CreateBuilder<DecklistCard>();
        var problems = ImmutableList.CreateBuilder<DecklistProblem>();
        var section = DeckSection.Deck;
        var aboutDeck = false;

        var number = 0;
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            number++;
            var line = raw.Trim().Trim('\uFEFF').Replace('\u2019', '\'').Trim();
            var isComment = line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith('#');

            // Some sites write their headings as comments, such as "//Sideboard".
            if (HeadingPattern().Match(isComment ? line.TrimStart('/', '#', ' ') : line) is { Success: true } heading)
            {
                aboutDeck = heading.Groups["about"].Success;
                section = SectionNamed(heading.Groups["section"].Value) ?? section;
                continue;
            }
            if (line.Length == 0 || isComment)
                continue;
            if (aboutDeck && line.StartsWith("Name ", StringComparison.OrdinalIgnoreCase))
                continue; // the deck's own name, from an Arena export

            var (card, reason) = ParseCard(number, line, section);
            if (card is not null) cards.Add(card);
            else problems.Add(new DecklistProblem(number, raw.Trim(), reason));
        }
        return new Decklist(cards.ToImmutable(), problems.ToImmutable());
    }

    private static (DecklistCard? Card, string Reason) ParseCard(int number, string line, DeckSection section)
    {
        if (SideboardPrefix().Match(line) is { Success: true } prefix)
            (section, line) = (DeckSection.Sideboard, line[prefix.Length..]);

        line = TrailingNote().Replace(line, "");
        if (TrailingMarkers().Match(line) is { Success: true } markers)
        {
            // Archidekt says which section a card is in with a label at the end of its line.
            section = SectionNamed(SectionLabel().Match(markers.Value).Groups["section"].Value) ?? section;
            line = line[..markers.Index];
        }

        var copies = 1;
        if (CopiesPattern().Match(line) is { Success: true } count)
        {
            if (!int.TryParse(count.Groups["copies"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out copies) ||
                copies is < 1 or > Project.MaxCopiesPerAdd)
                return (null, $"Copies must be between 1 and {Project.MaxCopiesPerAdd}.");
            line = line[count.Length..];
        }

        var name = Slashes().Replace(Printing().Replace(line, ""), " // ").Trim();
        if (name.Length == 0 || name.All(char.IsDigit) || !name.Any(c => char.IsLetterOrDigit(c) || c == '_'))
            return (null, "There is no card name on this line.");
        if (name.Length > MaxNameLength || name.Any(char.IsControl))
            return (null, "This doesn't look like a card name.");
        return (new DecklistCard(number, copies, name, section), "");
    }

    private static DeckSection? SectionNamed(string word) => word.ToLowerInvariant() switch
    {
        "deck" or "main" or "maindeck" or "main deck" or "mainboard" => DeckSection.Deck,
        "commander" or "commanders" or "companion" => DeckSection.Commander,
        "sideboard" => DeckSection.Sideboard,
        "maybeboard" or "considering" => DeckSection.Maybeboard,
        _ => null,
    };

    // Type headings need a colon or a count, so they can't be confused with a card.
    [GeneratedRegex("""
        \A(?:(?<section>deck|main|main\ ?deck|mainboard|commanders?|companion|sideboard|maybeboard|considering)\s*:?\s*(?:\(\d+\)|\d+)?
        |(?<about>about)
        |(?:creatures?|lands?|instants?|sorcery|sorceries|artifacts?|enchantments?|planeswalkers?|battles?|spells?)\s*(?::|\(\d+\)|:\s*\(?\d+\)?))\z
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"\ASB:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SideboardPrefix();

    // "4 X" is four copies of a card called X, so the x only counts when a name follows it.
    [GeneratedRegex(@"\A(?<copies>\d+)(?:\s*[xX×]\s+|x(?=\S)|\s+|[xX×]?\z)")]
    private static partial Regex CopiesPattern();

    [GeneratedRegex(@"\s#.*\z")]
    private static partial Regex TrailingNote();

    [GeneratedRegex(@"(?:\s+(?:\*[A-Za-z]+\*|\[[^\[\]]*\]|\^[^^]*\^))+\s*\z")]
    private static partial Regex TrailingMarkers();

    [GeneratedRegex(@"\[(?<section>[A-Za-z]+)")]
    private static partial Regex SectionLabel();

    // One case throughout, or "Hazmat Suit (Used)" would lose part of its name.
    [GeneratedRegex(@"\s+\((?:[A-Z0-9]{2,6}|[a-z0-9]{2,6})\)(?:\s+\S*\d\S*)?\s*\z")]
    private static partial Regex Printing();

    // Only between letters, so a name like "Goblin 1/1" is left alone.
    [GeneratedRegex(@"(?<=\p{L})\s*/{1,3}\s*(?=\p{L})")]
    private static partial Regex Slashes();
}

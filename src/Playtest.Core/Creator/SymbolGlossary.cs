namespace Playtest.Core.Creator;

/// <summary>Every symbol a card's text or mana cost can hold, and what to type for it.</summary>
public static class SymbolGlossary
{
    private static readonly (string Code, string Name)[] Colours = [("W", "white"), ("U", "blue"), ("B", "black"), ("R", "red"), ("G", "green")];

    // In the order the real symbols have, which goes round the colours.
    private static readonly string[] Pairs = ["W/U", "W/B", "U/B", "U/R", "B/R", "B/G", "R/G", "R/W", "G/W", "G/U"];

    public static IReadOnlyList<(string Title, IReadOnlyList<(string Code, string Name)> Symbols)> Groups { get; } =
    [
        ("Mana", [.. Colours.Select(c => (c.Code, $"One {c.Name} mana")), ("C", "One colourless mana"), ("S", "One snow mana")]),
        ("Actions and counters", [("T", "Tap"), ("Q", "Untap"), ("E", "Energy"), ("TK", "Ticket"), ("A", "Acorn"), ("CHAOS", "Chaos"), ("PLANESWALKER", "Planeswalker")]),
        ("Any kind of mana", [.. Enumerable.Range(0, 21).Select(n => ($"{n}", $"{n} mana of any kind")), ("X", "X mana"), ("Y", "Y mana"), ("Z", "Z mana"), ("½", "Half a mana"), ("∞", "Endless mana")]),
        ("One or the other", [.. Pairs.Select(p => (p, Either(p)))]),
        ("Two of any kind, or one colour", [.. Colours.Select(c => ($"2/{c.Code}", $"Two of any kind, or {c.Name}"))]),
        ("Colourless, or one colour", [.. Colours.Select(c => ($"C/{c.Code}", $"Colourless or {c.Name}"))]),
        ("Mana or 2 life", [("P", "A colour or 2 life"), .. Colours.Select(c => ($"{c.Code}/P", $"{Capital(c.Name)} or 2 life")), .. Pairs.Select(p => ($"{p}/P", $"{Either(p)}, or 2 life"))]),
    ];

    private static string Either(string pair) => $"{Capital(NameOf(pair[0]))} or {NameOf(pair[2])}";

    private static string NameOf(char colour) => Colours.First(c => c.Code[0] == colour).Name;

    private static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];
}

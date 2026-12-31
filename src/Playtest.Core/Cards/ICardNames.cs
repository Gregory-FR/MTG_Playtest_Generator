using System.Text.RegularExpressions;

namespace Playtest.Core.Cards;

public interface ICardNames
{
    /// <summary>Best first. Never fails: without a list of names there are no suggestions.</summary>
    Task<IReadOnlyList<string>> SuggestAsync(string typed, int most, CancellationToken cancel = default);
}

/// <param name="names">Every name there is.</param>
/// <param name="popular">The most played first. Needn't hold every name.</param>
public sealed partial class CardNameIndex(IEnumerable<string> names, IEnumerable<string>? popular = null)
{
    private const int FewestLetters = 2;

    // Shorter ones are mostly unfinished: "for" is likelier to become Forest than to be the "for" in Go for the Throat.
    private const int FewestInAWholeWord = 4;

    // In the order equally good ones are given: the most played, then by the alphabet.
    private readonly Entry[] _names = InOrder(names, popular ?? []);

    private sealed record Entry(string Name, string Key, string[] Words);

    // Later ones are worse.
    private enum Match { Exact, WholeWords, WordStart, WordsInAnyOrder, InsideAWord, None }

    /// <summary>Best first, wherever in the name it is. If there are none, ones spelt nearly like it.</summary>
    public IReadOnlyList<string> Best(string typed, int most)
    {
        if (string.IsNullOrWhiteSpace(typed)) return [];
        var key = CardNames.Key(typed);
        if (key.Length < FewestLetters) return [];
        var words = WordsOf(typed);
        string[] found = [.. _names.Select(n => (n.Name, Match: MatchOf(n, key, words)))
            .Where(n => n.Match != Match.None)
            .OrderBy(n => n.Match).Take(most).Select(n => n.Name)]; // a stable sort, so the order above is kept
        return found.Length > 0 ? found : Nearly(key, most);
    }

    private static Entry[] InOrder(IEnumerable<string> names, IEnumerable<string> popular)
    {
        var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in popular) places.TryAdd(name, places.Count);
        return [.. names.OrderBy(n => places.GetValueOrDefault(n, int.MaxValue)).ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(n => new Entry(n, CardNames.Key(n), WordsOf(n)))];
    }

    // "Ashnod's" is one word, and "Lim-Dûl's" two.
    private static string[] WordsOf(string name) =>
        [.. NotInAWord().Split(name).Where(w => w.Any(char.IsLetterOrDigit)).Select(CardNames.Key)];

    private static Match MatchOf(Entry name, string key, string[] words)
    {
        if (name.Key == key) return Match.Exact;
        var isInside = name.Key.Contains(key, StringComparison.Ordinal);
        var best = isInside ? Match.InsideAWord : Match.None;
        if (isInside)
        {
            var start = 0;
            foreach (var word in name.Words)
            {
                if (string.CompareOrdinal(name.Key, start, key, 0, key.Length) == 0)
                {
                    if (key.Length >= FewestInAWholeWord && EndsAWord(name.Words, start + key.Length)) return Match.WholeWords;
                    best = Match.WordStart;
                }
                start += word.Length;
            }
        }
        return best > Match.WordsInAnyOrder && words.Length > 1 && words.All(w => name.Words.Any(n => n.StartsWith(w, StringComparison.Ordinal)))
            ? Match.WordsInAnyOrder
            : best;
    }

    private static bool EndsAWord(string[] words, int at)
    {
        foreach (var word in words)
        {
            at -= word.Length;
            if (at <= 0) return at == 0;
        }
        return false;
    }

    private string[] Nearly(string key, int most)
    {
        var slips = key.Length switch { < 4 => 0, < 7 => 1, < 11 => 2, _ => 3 };
        if (slips == 0) return [];
        return [.. _names.Select(n => (n.Name, n.Key.Length, Slips: Slips(key, n.Key)))
            .Where(n => Math.Min(n.Slips.Whole, n.Slips.Start) <= slips)
            .OrderBy(n => n.Slips.Whole <= slips ? 0 : 1).ThenBy(n => n.Slips.Whole <= slips ? n.Slips.Whole : n.Slips.Start).ThenBy(n => n.Length)
            .Take(most).Select(n => n.Name)];
    }

    // Letters missed, added, mistaken or swapped with the next, against the whole name and against its start, as when still typing.
    private static (int Whole, int Start) Slips(string typed, string name)
    {
        const int beyond = 4; // more than are ever allowed
        var length = Math.Min(name.Length, typed.Length + beyond);
        Span<int> before = stackalloc int[length + 1], last = stackalloc int[length + 1], row = stackalloc int[length + 1];
        for (var j = 0; j <= length; j++) last[j] = j;
        for (var i = 1; i <= typed.Length; i++)
        {
            row[0] = i;
            var least = i;
            for (var j = 1; j <= length; j++)
            {
                var slips = Math.Min(last[j - 1] + (typed[i - 1] == name[j - 1] ? 0 : 1), Math.Min(last[j], row[j - 1]) + 1);
                if (i > 1 && j > 1 && typed[i - 1] == name[j - 2] && typed[i - 2] == name[j - 1]) slips = Math.Min(slips, before[j - 2] + 1);
                row[j] = slips;
                least = Math.Min(least, slips);
            }
            if (least >= beyond) return (beyond, beyond);
            var spare = before;
            before = last;
            last = row;
            row = spare;
        }
        var start = beyond;
        foreach (var slips in last) start = Math.Min(start, slips);
        return (length == name.Length ? last[length] : beyond, start);
    }

    [GeneratedRegex(@"[^\p{L}\p{M}\p{N}'\u2019]+")]
    private static partial Regex NotInAWord();
}

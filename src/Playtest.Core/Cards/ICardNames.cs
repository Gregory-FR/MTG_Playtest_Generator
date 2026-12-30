namespace Playtest.Core.Cards;

public interface ICardNames
{
    /// <summary>Best first. Never fails: without a list of names there are no suggestions.</summary>
    Task<IReadOnlyList<string>> SuggestAsync(string typed, int most, CancellationToken cancel = default);
}

public sealed class CardNameIndex(IEnumerable<string> names)
{
    private const int FewestLetters = 2;

    private readonly (string Name, string Key)[] _names = [.. names.Select(n => (n, CardNames.Key(n))).OrderBy(n => n.n, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Best first: the exact name, then ones that start like it, then ones with such a word, then the rest. If there are none, ones spelt nearly like it.</summary>
    public IReadOnlyList<string> Best(string typed, int most)
    {
        if (string.IsNullOrWhiteSpace(typed)) return [];
        var key = CardNames.Key(typed);
        if (key.Length < FewestLetters) return [];
        string[] found = [.. _names.Where(n => n.Key.Contains(key, StringComparison.Ordinal))
            .Select(n => (n.Name, Rank: Rank(n.Name, n.Key, key)))
            .OrderBy(n => n.Rank).Take(most).Select(n => n.Name)]; // a stable sort, so each rank stays alphabetical
        return found.Length > 0 ? found : Nearly(key, most);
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

    private static int Rank(string name, string whole, string key)
    {
        if (whole == key) return 0;
        if (whole.StartsWith(key, StringComparison.Ordinal)) return 1;
        for (var i = 1; i < name.Length; i++)
        {
            if (!char.IsLetterOrDigit(name[i - 1]) && name[i - 1] != '\'' && CardNames.Key(name[i..]).StartsWith(key, StringComparison.Ordinal))
                return 2;
        }
        return 3;
    }
}

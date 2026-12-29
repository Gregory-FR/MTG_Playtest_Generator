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

    /// <summary>Best first: the exact name, then ones that start like it, then ones with such a word, then the rest.</summary>
    public IReadOnlyList<string> Best(string typed, int most)
    {
        if (string.IsNullOrWhiteSpace(typed)) return [];
        var key = CardNames.Key(typed);
        if (key.Length < FewestLetters) return [];
        return [.. _names.Where(n => n.Key.Contains(key, StringComparison.Ordinal))
            .Select(n => (n.Name, Rank: Rank(n.Name, n.Key, key)))
            .OrderBy(n => n.Rank).Take(most).Select(n => n.Name)]; // a stable sort, so each rank stays alphabetical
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

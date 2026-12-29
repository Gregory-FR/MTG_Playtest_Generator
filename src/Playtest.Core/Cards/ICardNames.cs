namespace Playtest.Core.Cards;

/// <summary>Suggests real card names while one is being typed.</summary>
public interface ICardNames
{
    /// <summary>The likeliest names, best first. Never fails: without a list of names there are simply no suggestions.</summary>
    Task<IReadOnlyList<string>> SuggestAsync(string typed, int most, CancellationToken cancel = default);
}

/// <summary>Every card name, ready to be searched on each key press.</summary>
public sealed class CardNameIndex(IEnumerable<string> names)
{
    private const int FewestLetters = 2;

    private readonly (string Name, string Key)[] _names = [.. names.Select(n => (n, CardNames.Key(n))).OrderBy(n => n.n, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The exact name comes first, then names that start like it, then ones with such a word, then the rest.</summary>
    public IReadOnlyList<string> Best(string typed, int most)
    {
        if (string.IsNullOrWhiteSpace(typed)) return [];
        var key = CardNames.Key(typed);
        if (key.Length < FewestLetters) return [];
        return [.. _names.Where(n => n.Key.Contains(key, StringComparison.Ordinal))
            .Select(n => (n.Name, Rank: Rank(n.Name, n.Key, key)))
            .OrderBy(n => n.Rank).Take(most).Select(n => n.Name)]; // OrderBy keeps the alphabetical order within a rank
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

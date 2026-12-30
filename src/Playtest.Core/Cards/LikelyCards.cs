namespace Playtest.Core.Cards;

public static class LikelyCards
{
    /// <summary>For names that weren't found, the card at the top of their suggestions. Names without one are left out.</summary>
    public static async Task<IReadOnlyDictionary<string, CardInfo>> FindLikelyAsync(
        this ICardDatabase database, ICardNames names, IEnumerable<string> notFound, CancellationToken cancel = default)
    {
        var meant = new Dictionary<string, CardInfo>(StringComparer.OrdinalIgnoreCase);
        var likely = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in notFound)
        {
            if (await names.SuggestAsync(name, 1, cancel) is [var best]) likely[name] = best;
        }
        if (likely.Count == 0) return meant;
        var lookup = await database.FindAsync([.. likely.Values.Distinct()], cancel);
        foreach (var (name, best) in likely)
        {
            if (lookup.Found.TryGetValue(best, out var card)) meant[name] = card;
        }
        return meant;
    }
}

namespace Playtest.Core.Drives;

/// <param name="Style">What to show for this file, from its brackets or its folder.</param>
/// <param name="IsExact">False when only a plural, or one side of an "&amp;", differs.</param>
public sealed record ArtNameMatch(DriveFile File, string Style, bool IsExact);

/// <summary>Finds a card's art by file name. Built once per Drive, so each lookup is instant however big the Drive is.</summary>
public sealed class ArtNameIndex
{
    private enum Reading { Normal, Numbered, Whole }

    private sealed record Entry(DriveFile File, ArtFileName Name, Reading Reading);

    private readonly Dictionary<string, List<Entry>> _exact = [];
    private readonly Dictionary<string, List<Entry>> _loose = [];

    public ArtNameIndex(IEnumerable<DriveFile> files)
    {
        foreach (var file in files)
        {
            if (file.Kind != DriveFileKind.Image) continue;
            var name = ArtFileName.Parse(file.Name);
            var normal = new Entry(file, name, Reading.Normal);

            foreach (var key in ExactKeys(name.CardName))
                Add(_exact, key, normal);
            // A last number might be a version or part of the name, so the file is filed under both.
            if (name.Numbered is { } numbered)
                Add(_exact, CardNameKey.Exact(numbered), normal with { Reading = Reading.Numbered });
            if (name.Label is not null)
                Add(_exact, CardNameKey.Exact(name.Whole), normal with { Reading = Reading.Whole });

            foreach (var part in (string[])[name.CardName, .. ArtFileName.Halves(name.CardName, "//") ?? [], .. ArtFileName.Halves(name.CardName, " & ") ?? []])
                Add(_loose, CardNameKey.Loose(part), normal);
        }
    }

    public IReadOnlyList<ArtNameMatch> Find(string cardName)
    {
        var found = Collect(_exact, ExactKeys(cardName));
        if (found.Count > 0)
            return [.. found.Select(e => new ArtNameMatch(e.File, StyleOf(e), true))];

        // Near matches could be another card, so they only appear when this Drive has nothing better, and say so.
        string[] parts = [cardName, .. ArtFileName.Halves(cardName, "//") ?? []];
        return [.. Collect(_loose, parts.Select(CardNameKey.Loose))
            .Select(e => new ArtNameMatch(e.File, $"{StyleOf(e)} (file named {e.Name.CardName})", false))];
    }

    private static IEnumerable<string> ExactKeys(string name)
    {
        yield return CardNameKey.Exact(name);
        if (name.Contains(" & ", StringComparison.Ordinal)) // the same card may be filed as "A _ B"
            yield return CardNameKey.Exact(name.Replace(" & ", " ", StringComparison.Ordinal));
        foreach (var half in ArtFileName.Halves(name, "//") ?? [])
            yield return CardNameKey.Exact(half);
    }

    private static List<Entry> Collect(Dictionary<string, List<Entry>> index, IEnumerable<string> keys)
    {
        var (found, seen) = (new List<Entry>(), new HashSet<string>());
        foreach (var key in keys)
            found.AddRange(index.GetValueOrDefault(key, []).Where(e => seen.Add(e.File.Id)));
        return found;
    }

    private static void Add(Dictionary<string, List<Entry>> index, string key, Entry entry)
    {
        if (key.Length == 0) return;
        if (!index.TryGetValue(key, out var entries))
            index[key] = entries = [];
        entries.Add(entry);
    }

    private static string StyleOf(Entry entry)
    {
        var label = entry.Reading == Reading.Whole ? null : entry.Name.Label;
        var style = label ?? (entry.File.FolderName is { Length: > 0 } folder ? folder : "No style given");
        return entry.Name.Version is { } version && entry.Reading == Reading.Normal ? $"{style}, version {version}" : style;
    }
}

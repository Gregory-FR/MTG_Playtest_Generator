using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Scryfall;

/// <param name="files">The frame pack's. A set with coloured symbols of its own there always wears those.</param>
/// <summary>Knows whose symbol each set wears. Promos and tokens mostly wear another set's. Scryfall's list is kept for a week.</summary>
public sealed partial class ScryfallSets(ScryfallApi api, IReadOnlySet<string> files, string cacheFile, TimeProvider? time = null) : ISetSymbols
{
    private static readonly Uri Address = new($"https://{ScryfallApi.Host}/sets");
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(7), AskAgain = TimeSpan.FromHours(1);

    private sealed record Entry(string Icon, string Name, string Released);
    private sealed record Saved(DateTimeOffset At, ImmutableDictionary<string, Entry> Sets);

    private readonly HashSet<string> _own = [.. files.Select(f => OwnSymbol().Match(f)).Where(m => m.Success).Select(m => m.Groups[1].Value)];
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private Saved? _saved;
    private DateTimeOffset _failedAt;
    private bool _isLoaded;

    /// <summary>The name of the set's symbol, which is often its own code. Never fails: without an answer it is the code itself.</summary>
    public async Task<string> IconAsync(string set, CancellationToken cancel = default) =>
        _own.Contains(set) ? set : (await SetsAsync(set, cancel))?.GetValueOrDefault(set)?.Icon ?? set;

    public async Task<string> ForAsync(string printed, CancellationToken cancel = default) =>
        SetRarity.Split(printed) is var (set, rarity) && set.Length > 0 ? $"{await IconAsync(set, cancel)}-{rarity}" : "";

    public async Task<string?> OfArtAsync(ArtRef art, CancellationToken cancel = default)
    {
        if (FrameArt.SymbolOf(art) is { } chosen) return chosen;
        if (ScryfallArt.PrintingOf(art) is not { } printing) return null;
        using var card = await api.AskAsync(() => new HttpRequestMessage(HttpMethod.Get, new Uri($"https://{ScryfallApi.Host}/cards/{printing:D}")), cancel);
        return card is null || ScryfallJson.SetSymbol(card.RootElement) is not { Length: > 0 } printed ? null : await ForAsync(printed, cancel);
    }

    public async Task<IReadOnlyList<SetSymbolChoice>> ListAsync(CancellationToken cancel = default)
    {
        var sets = await SetsAsync(null, cancel) ?? throw new OutsideServiceException("The list of sets can't be reached. Check your internet connection and try again.");
        // One of each symbol, named after the set it belongs to. Scryfall's "default" only means that it has none.
        return [.. sets.GroupBy(s => _own.Contains(s.Key) ? s.Key : s.Value.Icon)
            .Where(g => g.Key != "default")
            .Select(g => (g.Key, Main: g.OrderByDescending(s => s.Key == g.Key).ThenBy(s => s.Value.Released, StringComparer.Ordinal).First().Value, All: g))
            .OrderByDescending(g => g.Main.Released, StringComparer.Ordinal).ThenBy(g => g.Main.Name, StringComparer.Ordinal)
            .Select(g => new SetSymbolChoice(g.Key, g.Main.Name, string.Join(' ', g.All.Select(s => $"{s.Key} {s.Value.Name}")))),
            .. Guilds.Where(_own.Contains).Select(g => new SetSymbolChoice(g, $"{char.ToUpperInvariant(g[0])}{g[1..]} guild", $"{g} guild"))];
    }

    // These have symbols but aren't sets.
    private static readonly string[] Guilds = ["azorius", "boros", "dimir", "golgari", "gruul", "izzet", "orzhov", "rakdos", "selesnya", "simic"];

    /// <summary>The list, asked for again when it is old. Null if there never was an answer.</summary>
    private async Task<ImmutableDictionary<string, Entry>?> SetsAsync(string? wanted, CancellationToken cancel)
    {
        await _oneAtATime.WaitAsync(cancel);
        try
        {
            await LoadAsync(cancel);
            var now = _time.GetUtcNow();
            // A set the list hasn't got is probably new, so a day is long enough to wait for that.
            var isOld = _saved is null || now - _saved.At > (wanted is null || _saved.Sets.ContainsKey(wanted) ? Fresh : TimeSpan.FromDays(1));
            if (isOld && now - _failedAt > AskAgain)
                await AskAsync(now, cancel);
            return _saved?.Sets;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task AskAsync(DateTimeOffset now, CancellationToken cancel)
    {
        try
        {
            using var answer = await api.AskAsync(() => new HttpRequestMessage(HttpMethod.Get, Address), cancel);
            if (answer is null || !answer.RootElement.TryGetProperty("data", out var sets))
            {
                _failedAt = now;
                return;
            }
            var icons = ImmutableDictionary.CreateBuilder<string, Entry>();
            foreach (var set in sets.EnumerateArray())
            {
                if (ScryfallJson.Text(set, "code") is { } code && IconName().Match(ScryfallJson.Text(set, "icon_svg_uri") ?? "") is { Success: true } icon)
                    icons[code] = new Entry(icon.Groups[1].Value, ScryfallJson.Text(set, "name") ?? code, ScryfallJson.Text(set, "released_at") ?? "");
            }
            _saved = new Saved(now, icons.ToImmutable());
            await VersionedJson.WriteAsync(cacheFile, _saved, cancel);
        }
        catch (Exception e) when (e is OutsideServiceException or InvalidOperationException)
        {
            _failedAt = now; // an older list, or none, still gives most sets the right symbol
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Good for now, and asked for again next time.
        }
    }

    private async Task LoadAsync(CancellationToken cancel)
    {
        if (_isLoaded) return;
        try
        {
            if (File.Exists(cacheFile))
                _saved = await VersionedJson.ReadAsync<Saved>(cacheFile, cancel);
        }
        catch (SavedFileException) { }
        _isLoaded = true;
    }

    [GeneratedRegex(@"\Aimg/setSymbols/official/([a-z0-9]+)-[a-z]\.")]
    private static partial Regex OwnSymbol();

    [GeneratedRegex(@"/sets/([a-z0-9]{2,16})\.svg(\?|\z)")]
    private static partial Regex IconName();
}

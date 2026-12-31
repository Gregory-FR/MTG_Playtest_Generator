using System.Collections.Immutable;
using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Services.Storage;

namespace Playtest.Services.Scryfall;

/// <summary>Keeps Scryfall's whole list of names, so typing asks it nothing and works offline.</summary>
public sealed class ScryfallNames(ScryfallApi api, string cacheFile, TimeProvider? time = null) : ICardNames
{
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(3), AskAgain = TimeSpan.FromMinutes(2);

    private sealed record Saved(DateTimeOffset At, ImmutableList<string> Names);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private CardNameIndex? _index;
    private DateTimeOffset _at, _failedAt;
    private bool _isLoaded;

    public async Task<IReadOnlyList<string>> SuggestAsync(string typed, int most, CancellationToken cancel = default)
    {
        await _oneAtATime.WaitAsync(cancel);
        try
        {
            if (!_isLoaded) await LoadAsync(cancel);
            var now = _time.GetUtcNow();
            if ((_index is null || now - _at > Fresh) && now - _failedAt > AskAgain)
                await AskAsync(now, cancel);
        }
        finally
        {
            _oneAtATime.Release();
        }
        return _index?.Best(typed, most) ?? [];
    }

    private async Task AskAsync(DateTimeOffset now, CancellationToken cancel)
    {
        ImmutableList<string>? names = null;
        try { names = await api.GetAsync("catalog/card-names", ReadNames, cancel); }
        catch (OutsideServiceException) { } // an older list is still a good one
        if (names is null)
        {
            _failedAt = now;
            return;
        }
        (_index, _at) = (IndexOf(names), now);
        await VersionedJson.RememberAsync(cacheFile, new Saved(now, names), cancel);
    }

    private static CardNameIndex IndexOf(IEnumerable<string> names)
    {
        using var list = new StreamReader(typeof(ScryfallNames).Assembly.GetManifestResourceStream("PopularCards.txt")!);
        return new CardNameIndex(names, list.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(n => n[0] != '#'));
    }

    private static ImmutableList<string> ReadNames(JsonElement answer) =>
        [.. answer.GetProperty("data").EnumerateArray().Select(n => n.GetString()).OfType<string>().Where(n => !string.IsNullOrWhiteSpace(n))];

    private async Task LoadAsync(CancellationToken cancel)
    {
        if (await VersionedJson.RecallAsync<Saved>(cacheFile, cancel) is { } saved)
            (_index, _at) = (IndexOf(saved.Names.Where(n => n is not null)), saved.At);
        _isLoaded = true;
    }
}

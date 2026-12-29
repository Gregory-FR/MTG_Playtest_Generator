using System.Collections.Immutable;
using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Scryfall;

/// <summary>
/// Scryfall's list of every card name, fetched once and kept for a few days. Searching it here is instant,
/// works offline and asks Scryfall nothing while someone types.
/// </summary>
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
        (_index, _at) = (new CardNameIndex(names), now);
        try { await VersionedJson.WriteAsync(cacheFile, new Saved(now, names), cancel); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // good for now, and asked for again next time
    }

    private static ImmutableList<string> ReadNames(JsonElement answer) =>
        [.. answer.GetProperty("data").EnumerateArray().Select(n => n.GetString()).OfType<string>().Where(n => !string.IsNullOrWhiteSpace(n))];

    private async Task LoadAsync(CancellationToken cancel)
    {
        try
        {
            if (File.Exists(cacheFile))
            {
                var saved = await VersionedJson.ReadAsync<Saved>(cacheFile, cancel);
                (_index, _at) = (new CardNameIndex(saved.Names.Where(n => n is not null)), saved.At);
            }
        }
        catch (SavedFileException) { } // it is fetched again
        _isLoaded = true;
    }
}

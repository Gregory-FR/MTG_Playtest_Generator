using System.Collections.Immutable;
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
    private static readonly Uri Address = new($"https://{ScryfallApi.Host}/catalog/card-names");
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
        try
        {
            using var answer = await api.AskAsync(() => new HttpRequestMessage(HttpMethod.Get, Address), cancel);
            if (answer is null || !answer.RootElement.TryGetProperty("data", out var data))
            {
                _failedAt = now;
                return;
            }
            var names = data.EnumerateArray().Select(n => n.GetString()).Where(n => !string.IsNullOrWhiteSpace(n)).OfType<string>().ToImmutableList();
            (_index, _at) = (new CardNameIndex(names), now);
            await VersionedJson.WriteAsync(cacheFile, new Saved(now, names), cancel);
        }
        catch (Exception e) when (e is OutsideServiceException or InvalidOperationException)
        {
            _failedAt = now; // an older list is still a good one
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Good for now, and asked for again next time.
        }
    }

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

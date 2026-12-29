using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Scryfall;

/// <param name="files">The frame pack's. A set with coloured symbols of its own there always wears those.</param>
/// <summary>Knows whose symbol each set wears. Promos and tokens mostly wear another set's. Scryfall's list is kept for a week.</summary>
public sealed partial class ScryfallSets(ScryfallApi api, IReadOnlySet<string> files, string cacheFile, TimeProvider? time = null)
{
    private static readonly Uri Address = new($"https://{ScryfallApi.Host}/sets");
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(7), AskAgain = TimeSpan.FromHours(1);

    private sealed record Saved(DateTimeOffset At, ImmutableDictionary<string, string> Icons);

    private readonly HashSet<string> _own = [.. files.Select(f => OwnSymbol().Match(f)).Where(m => m.Success).Select(m => m.Groups[1].Value)];
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private Saved? _saved;
    private DateTimeOffset _failedAt;
    private bool _isLoaded;

    /// <summary>The name of the set's symbol, which is often its own code. Never fails: without an answer it is the code itself.</summary>
    public async Task<string> IconAsync(string set, CancellationToken cancel = default)
    {
        if (_own.Contains(set)) return set;
        await _oneAtATime.WaitAsync(cancel);
        try
        {
            await LoadAsync(cancel);
            var now = _time.GetUtcNow();
            // A set the list hasn't got is probably new, so a day is long enough to wait for that.
            var isOld = _saved is null || now - _saved.At > (_saved.Icons.ContainsKey(set) ? Fresh : TimeSpan.FromDays(1));
            if (isOld && now - _failedAt > AskAgain)
                await AskAsync(now, cancel);
            return _saved?.Icons.GetValueOrDefault(set) ?? set;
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
            if (answer is null || !answer.RootElement.TryGetProperty("data", out var sets)) return;
            var icons = ImmutableDictionary.CreateBuilder<string, string>();
            foreach (var set in sets.EnumerateArray())
            {
                if (ScryfallJson.Text(set, "code") is { } code && IconName().Match(ScryfallJson.Text(set, "icon_svg_uri") ?? "") is { Success: true } icon)
                    icons[code] = icon.Groups[1].Value;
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

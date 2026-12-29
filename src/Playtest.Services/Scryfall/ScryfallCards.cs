using System.Collections.Immutable;
using System.Net.Http.Json;
using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Scryfall;

/// <summary>Looks up card text on Scryfall and remembers every answer on disk, so a card is only ever asked about once.</summary>
public sealed class ScryfallCards(ScryfallApi api, string cacheFile) : ICardDatabase
{
    private const int NamesPerRequest = 75;
    private static readonly Uri Address = new($"https://{ScryfallApi.Host}/cards/collection");

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Dictionary<string, CardInfo> _byFullName = [];
    private readonly Dictionary<string, CardInfo> _byFrontFace = [];
    private bool _isLoaded;

    public async Task<CardLookup> FindAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default)
    {
        await _oneAtATime.WaitAsync(cancel);
        try
        {
            await LoadCacheAsync(cancel);

            var unknown = names
                .Where(n => !string.IsNullOrWhiteSpace(n) && Known(n)?.SetSymbol is null) // cards remembered before symbols were are asked for once more
                .SelectMany(n => Askable(n.Trim()))
                .DistinctBy(CardNames.Key);
            try
            {
                foreach (var batch in unknown.Chunk(NamesPerRequest))
                {
                    await AskAsync(batch, cancel);
                    await SaveCacheAsync(cancel); // after each batch, so a failure later on loses nothing
                }
            }
            catch (OutsideServiceException) when (names.All(n => string.IsNullOrWhiteSpace(n) || Known(n) is not null))
            {
                // Everything is known but for some symbols, which can wait.
            }

            var found = new Dictionary<string, CardInfo>(StringComparer.OrdinalIgnoreCase);
            var missing = new List<string>();
            foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Known(name) is { } card) found[name] = card;
                else missing.Add(name);
            }
            return new CardLookup(found, missing);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task AskAsync(string[] names, CancellationToken cancel)
    {
        using var answer = await api.AskAsync(() => new HttpRequestMessage(HttpMethod.Post, Address)
        {
            Content = JsonContent.Create(new { identifiers = names.Select(n => new { name = n }) }),
        }, cancel);
        if (answer is null) return;
        try
        {
            foreach (var card in answer.RootElement.GetProperty("data").EnumerateArray())
                Remember(ScryfallJson.ReadCard(card));
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw ScryfallApi.Unreadable(e);
        }
    }

    // Scryfall's list lookup knows a card with two names only by its first one. "SP//dr" is one name though, so
    // when the slashes have no spaces around them it is asked about both ways.
    private static IEnumerable<string> Askable(string name)
    {
        if (name.IndexOf(" // ", StringComparison.Ordinal) is > 0 and var spaced)
            return [name[..spaced].TrimEnd()];
        return name.IndexOf('/') is > 0 and var slash ? [name, name[..slash].TrimEnd()] : [name];
    }

    // A whole name wins over a front face, in case one card's name is another's front face.
    private CardInfo? Known(string name)
    {
        var key = CardNames.Key(name);
        return _byFullName.GetValueOrDefault(key) ?? _byFrontFace.GetValueOrDefault(key);
    }

    private void Remember(CardInfo card)
    {
        _byFullName[CardNames.Key(card.Name)] = card;
        _byFrontFace[CardNames.Key(card.Faces[0].Name)] = card;
    }

    private async Task LoadCacheAsync(CancellationToken cancel)
    {
        if (_isLoaded) return;
        try
        {
            if (File.Exists(cacheFile))
            {
                foreach (var card in await VersionedJson.ReadAsync<ImmutableList<CardInfo>>(cacheFile, cancel))
                {
                    if (card is { Faces: [not null, ..] }) Remember(card);
                }
            }
        }
        catch (SavedFileException)
        {
            // Only a memory of earlier answers. It fills up again.
        }
        _isLoaded = true;
    }

    private async Task SaveCacheAsync(CancellationToken cancel)
    {
        try
        {
            await VersionedJson.WriteAsync(cacheFile, _byFullName.Values.ToImmutableList(), cancel);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The answers are still good for now. They are just asked for again next time.
        }
    }
}

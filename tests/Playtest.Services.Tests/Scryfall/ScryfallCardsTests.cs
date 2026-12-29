using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Playtest.Core.Cards;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Http;

namespace Playtest.Services.Tests.Scryfall;

public sealed class ScryfallCardsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FastClock _clock = new();

    public void Dispose() => _folder.Dispose();

    private string CacheFile => Path.Combine(_folder.Path, "Cards", "scryfall.json");

    private ScryfallCards Database(FakeWeb web) => new(FakeScryfall.Api(web, _clock), CacheFile);

    private static Task<CardLookup> Find(ScryfallCards database, params string[] names) =>
        database.FindAsync(names, TestContext.Current.CancellationToken);

    private async Task<CardInfo> Read(JsonObject card, string? askFor = null)
    {
        var web = new FakeWeb(_ => FakeScryfall.Json(new { data = new[] { card } }));
        askFor ??= (string)card["name"]!;
        return (await Find(Database(web), askFor)).Found[askFor];
    }

    [Fact]
    public async Task Names_are_asked_for_75_at_a_time_and_never_faster_than_twice_a_second()
    {
        var sizes = new List<int>();
        var web = new FakeWeb(r =>
        {
            Assert.Equal((HttpMethod.Post, "/cards/collection"), (r.Method, r.RequestUri!.AbsolutePath));
            Assert.NotEmpty(r.Headers.UserAgent);
            Assert.NotEmpty(r.Headers.Accept);
            sizes.Add(FakeScryfall.NamesIn(r).Length);
            return FakeScryfall.Collection(r);
        });

        var lookup = await Find(Database(web), [.. Enumerable.Range(0, 160).Select(i => $"Card {i}")]);

        Assert.Equal(160, lookup.Found.Count);
        Assert.Equal([75, 75, 10], sizes);
        Assert.Equal(2, _clock.Waits.Count);
        Assert.All(_clock.Waits, w => Assert.Equal(500, w.TotalMilliseconds));
    }

    [Fact]
    public async Task Names_that_match_nothing_are_returned_exactly_as_typed()
    {
        var lookup = await Find(Database(new FakeWeb(r => FakeScryfall.Collection(r, "Stompign  Ground"))), "Stompign  Ground", "Forest", "");
        Assert.Equal(["Stompign  Ground", ""], lookup.NotFound);
        Assert.Equal("Forest", lookup.Found["FOREST"].Name);
    }

    [Fact]
    public async Task Answers_are_remembered_after_a_restart()
    {
        await Find(Database(new FakeWeb(r => FakeScryfall.Collection(r))), "Forest");

        var web = new FakeWeb(_ => throw new HttpRequestException("offline"));
        var lookup = await Find(Database(web), "forest", "FOREST");

        Assert.Equal("{G}", lookup.Found["forest"].Faces[0].ManaCost);
        Assert.Empty(web.Requests);
    }

    [Fact]
    public async Task Cards_remembered_before_symbols_were_are_asked_for_once_more()
    {
        await Find(Database(new FakeWeb(r => FakeScryfall.Collection(r))), "Forest");
        var old = JsonNode.Parse(await File.ReadAllTextAsync(CacheFile, TestContext.Current.CancellationToken))!;
        Forget(old);
        await File.WriteAllTextAsync(CacheFile, old.ToJsonString(), TestContext.Current.CancellationToken);

        // Without a connection the card is still known, only not its symbol.
        var offline = await Find(Database(new FakeWeb(_ => throw new HttpRequestException("offline"))), "Forest");
        Assert.Null(offline.Found["Forest"].SetSymbol);

        var web = new FakeWeb(_ => FakeScryfall.Json(new { data = new[] { new { name = "Forest", type_line = "Basic Land — Forest", set = "fin", rarity = "common" } } }));
        var database = Database(web);
        await Find(database, "Forest");
        Assert.Equal("fin-c", (await Find(database, "Forest")).Found["Forest"].SetSymbol);
        Assert.Single(web.Requests);

        static void Forget(JsonNode? node)
        {
            if (node is JsonArray list)
                foreach (var item in list) Forget(item);
            if (node is not JsonObject parts) return;
            foreach (var name in parts.Select(p => p.Key).ToArray())
                if (name.Equals("SetSymbol", StringComparison.OrdinalIgnoreCase)) parts.Remove(name);
                else Forget(parts[name]);
        }
    }

    [Fact]
    public async Task A_damaged_memory_is_simply_filled_again()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
        await File.WriteAllTextAsync(CacheFile, "{ nonsense", TestContext.Current.CancellationToken);
        Assert.Single((await Find(Database(new FakeWeb(r => FakeScryfall.Collection(r))), "Forest")).Found);
    }

    [Fact]
    public async Task Being_told_to_slow_down_stops_all_questions_for_30_seconds()
    {
        var web = new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        var database = Database(web);

        var error = await Assert.ThrowsAsync<OutsideServiceException>(() => Find(database, "Forest"));
        Assert.Contains("30 seconds", error.Message);
        _clock.Advance(TimeSpan.FromSeconds(29));
        await Assert.ThrowsAsync<OutsideServiceException>(() => Find(database, "Forest"));
        Assert.Single(web.Requests);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<OutsideServiceException>(() => Find(database, "Forest"));
        Assert.Equal(2, web.Requests.Count);
    }

    [Fact]
    public async Task A_longer_wait_is_respected_when_Scryfall_asks_for_one()
    {
        var answer = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        answer.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(90));
        var error = await Assert.ThrowsAsync<OutsideServiceException>(() => Find(Database(new FakeWeb(_ => answer)), "Forest"));
        Assert.Contains("90 seconds", error.Message);
    }

    [Fact]
    public async Task Finished_batches_are_kept_when_a_later_one_fails()
    {
        var requests = 0;
        var web = new FakeWeb(r => ++requests == 1 ? FakeScryfall.Collection(r) : new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var names = Enumerable.Range(0, 80).Select(i => $"Card {i}").ToArray();
        await Assert.ThrowsAsync<OutsideServiceException>(() => Find(Database(web), names));

        var again = new FakeWeb(r => FakeScryfall.Collection(r));
        Assert.Equal(75, (await Find(Database(again), names[..75])).Found.Count);
        Assert.Empty(again.Requests);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"data":[{"layout":"normal"}]}""")]
    [InlineData("""{"data":[7]}""")]
    [InlineData("""{"data":[null]}""")]
    public async Task An_unreadable_answer_is_an_ordinary_error(string body) =>
        await Assert.ThrowsAsync<OutsideServiceException>(() =>
            Find(Database(new FakeWeb(_ => new HttpResponseMessage { Content = new StringContent(body) })), "Forest"));

    [Theory]
    [InlineData("transform", true)]
    [InlineData("modal_dfc", true)]
    [InlineData("double_faced_token", true)]
    [InlineData("reversible_card", true)]
    [InlineData("split", false)]
    [InlineData("adventure", false)]
    [InlineData("flip", false)]
    public async Task Cards_with_two_faces_are_read_by_front_or_full_name(string layout, bool isDoubleFaced)
    {
        JsonObject Whole() => new()
        {
            ["name"] = "Front Side // Back Side", ["layout"] = layout,
            ["card_faces"] = new JsonArray(
                new JsonObject { ["name"] = "Front Side", ["mana_cost"] = "{R}", ["type_line"] = "Creature", ["oracle_text"] = "A", ["power"] = "1", ["toughness"] = "*", ["colors"] = new JsonArray("R") },
                new JsonObject { ["name"] = "Back Side", ["mana_cost"] = "", ["type_line"] = "Planeswalker", ["oracle_text"] = "B", ["loyalty"] = "4", ["colors"] = new JsonArray("R", "W") }),
        };

        var card = await Read(Whole(), "front side");
        Assert.Equal((isDoubleFaced, 2, "WR"), (card.IsDoubleFaced, card.Faces.Count, card.Colors));
        Assert.Equal(("1", "*"), (card.Faces[0].Power, card.Faces[0].Toughness));
        Assert.Equal(("Back Side", "4"), (card.Faces[1].Name, card.Faces[1].Loyalty));
        Assert.Equal(card.Name, (await Read(Whole(), "Front Side/Back Side")).Name);
    }

    [Theory]
    [InlineData("Fire // Ice", true)]
    [InlineData("Fire / Ice", true)]
    [InlineData("Fire/Ice", true)]
    [InlineData("Fire // Water", false)]
    [InlineData("SP//dr, Piloted by Peni", true)]
    public async Task Cards_with_two_names_are_asked_for_by_the_first_as_Scryfall_needs(string typed, bool isFound)
    {
        // Like the real service, this knows "Fire // Ice" only as "Fire".
        var web = new FakeWeb(r => FakeScryfall.Json(new
        {
            data = FakeScryfall.NamesIn(r)
                .Select(n => n switch { "Fire" => "Fire // Ice", "SP//dr, Piloted by Peni" => n, _ => null })
                .Where(n => n is not null).Select(n => new { name = n }),
        }));
        Assert.Equal(isFound, (await Find(Database(web), typed)).Found.ContainsKey(typed));
    }

    [Fact]
    public async Task Missing_details_are_left_empty()
    {
        var card = await Read(new JsonObject { ["name"] = "Bare" });
        Assert.Equal(("", "", null), (card.Faces[0].ManaCost, card.Colors, card.Faces[0].Power));
        Assert.False(card.IsDoubleFaced);
    }
}

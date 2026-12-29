using System.Net;
using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Http;

namespace Playtest.Services.Tests.Scryfall;

public sealed class ScryfallSetsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private string CacheFile => Path.Combine(_folder.Path, "sets.json");

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FakeWeb Web() => new(_ => FakeScryfall.Json(new
    {
        data = new object[]
        {
            new { code = "fin", name = "Final Fantasy", released_at = "2025-06-13", icon_svg_uri = "https://svgs.scryfall.io/sets/fin.svg?1798434000" },
            new { code = "pfin", name = "Final Fantasy Promos", released_at = "2025-06-13", icon_svg_uri = "https://svgs.scryfall.io/sets/fin.svg" },
            new { code = "fnm", name = "Friday Night Magic", released_at = "2000-02-01", icon_svg_uri = "https://svgs.scryfall.io/sets/dci.svg" },
            new { code = "bad", icon_svg_uri = "https://example.com/sets/../../x.svg" },
        },
    }));

    private ScryfallSets Sets(FakeWeb web) => new(FakeScryfall.Api(web), new HashSet<string> { "img/setSymbols/official/fnm-r.svg" }, CacheFile);

    [Fact]
    public async Task Each_set_wears_the_symbol_Scryfall_shows_and_the_list_is_kept()
    {
        var web = Web();
        var sets = Sets(web);
        Assert.Equal("fin", await sets.IconAsync("fin", Cancel));
        Assert.Equal("fin", await sets.IconAsync("pfin", Cancel));
        Assert.Equal("bad", await sets.IconAsync("bad", Cancel));
        Assert.Equal("fnm", await sets.IconAsync("fnm", Cancel)); // it has coloured ones of its own
        Assert.Equal("fin", await Sets(web).IconAsync("pfin", Cancel)); // the app was opened again
        Assert.Single(web.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task With_no_answer_a_set_goes_by_its_own_code_and_Scryfall_is_left_alone_for_a_while(HttpStatusCode answer)
    {
        var web = new FakeWeb(_ => new HttpResponseMessage(answer));
        var sets = Sets(web);
        Assert.Equal("pfin", await sets.IconAsync("pfin", Cancel));
        Assert.Equal("fin", await sets.IconAsync("fin", Cancel));
        Assert.Single(web.Requests);
    }

    [Fact]
    public async Task Symbols_are_listed_once_each_newest_first_and_found_by_any_set_that_wears_them()
    {
        var down = Sets(new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        await Assert.ThrowsAsync<OutsideServiceException>(() => down.ListAsync(Cancel));

        var list = await Sets(Web()).ListAsync(Cancel);
        Assert.Equal([("fin", "Final Fantasy"), ("fnm", "Friday Night Magic")], list.Select(c => (c.Code, c.Name)));
        Assert.Contains("Final Fantasy Promos", list[0].Names);
    }

    [Fact]
    public async Task Art_tells_which_printings_symbol_a_card_wears()
    {
        const string id = "8a5d85d7-b8d4-4f2a-9f3c-4c5f6a7b8c9d";
        var web = new FakeWeb(r => r.RequestUri!.AbsolutePath == $"/cards/{id}"
            ? FakeScryfall.Json(new { name = "Terra", set = "pfin", rarity = "mythic", released_at = "2025-06-13" })
            : FakeScryfall.Json(new { data = new[] { new { code = "pfin", icon_svg_uri = "https://svgs.scryfall.io/sets/fin.svg" } } }));
        var sets = Sets(web);
        Assert.Equal("fin-m", await sets.OfArtAsync(new ArtRef(ArtKind.Scryfall, $"https://cards.scryfall.io/grid/front/8/a/{id}.webp https://cards.scryfall.io/png/front/8/a/{id}.png", "S"), Cancel));
        Assert.Null(await sets.OfArtAsync(new ArtRef(ArtKind.Drive, "file", "S"), Cancel));
        Assert.Equal("", await sets.ForAsync("", Cancel));
    }
}

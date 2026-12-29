using System.Net;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Web;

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
            new { code = "fin", icon_svg_uri = "https://svgs.scryfall.io/sets/fin.svg?1798434000" },
            new { code = "pfin", icon_svg_uri = "https://svgs.scryfall.io/sets/fin.svg" },
            new { code = "fnm", icon_svg_uri = "https://svgs.scryfall.io/sets/dci.svg" },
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

    [Fact]
    public async Task With_no_answer_a_set_goes_by_its_own_code_and_Scryfall_is_left_alone_for_a_while()
    {
        var web = new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var sets = Sets(web);
        Assert.Equal("pfin", await sets.IconAsync("pfin", Cancel));
        Assert.Equal("fin", await sets.IconAsync("fin", Cancel));
        Assert.Single(web.Requests);
    }
}

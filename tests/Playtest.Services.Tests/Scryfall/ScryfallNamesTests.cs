using System.Net;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Http;

namespace Playtest.Services.Tests.Scryfall;

public sealed class ScryfallNamesTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private ScryfallNames Names(FakeWeb web) => new(FakeScryfall.Api(web), Path.Combine(_folder.Path, "names.json"));

    [Fact]
    public async Task The_list_is_fetched_once_and_kept_for_next_time()
    {
        var web = new FakeWeb(_ => FakeScryfall.Json(new { data = new[] { "Forest", "Sol Ring" } }));
        var names = Names(web);
        Assert.Equal(["Forest"], await names.SuggestAsync("for", 8, Cancel));
        Assert.Equal(["Sol Ring"], await names.SuggestAsync("ring", 8, Cancel));
        Assert.Equal(["Sol Ring"], await Names(web).SuggestAsync("sol", 8, Cancel)); // the app was opened again
        Assert.Single(web.Requests);
    }

    [Fact]
    public async Task Without_an_answer_there_are_no_suggestions_and_Scryfall_is_not_asked_on_every_key()
    {
        var web = new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var names = Names(web);
        Assert.Empty(await names.SuggestAsync("fo", 8, Cancel));
        Assert.Empty(await names.SuggestAsync("for", 8, Cancel));
        Assert.Single(web.Requests);
    }
}

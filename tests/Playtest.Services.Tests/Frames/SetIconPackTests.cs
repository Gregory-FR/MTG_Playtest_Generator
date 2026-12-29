using System.Net;
using System.Text;
using Playtest.Rendering.Creator.Real;
using Playtest.Services.Frames;
using Playtest.Services.Tests.Web;
using Playtest.Services.Web;

namespace Playtest.Services.Tests.Frames;

public sealed class SetIconPackTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed class NoFrames : IFramePack
    {
        public IReadOnlySet<string> Names { get; } = new HashSet<string> { "img/a.png" };
        public List<string> Asked { get; } = [];
        public Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default)
        {
            Asked.AddRange(names);
            return Task.CompletedTask;
        }

        public byte[] Read(string name) => [1];
    }

    private SetIconPack Pack(FakeWeb web, IFramePack? frames = null) => new(frames ?? new NoFrames(), new AllowedHttp([SetIconPack.Host], web), _folder.Path);

    private static HttpResponseMessage Svg() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("<svg/>")) };

    [Fact]
    public async Task A_symbol_is_downloaded_once_and_everything_else_comes_from_the_frames()
    {
        var web = new FakeWeb(_ => Svg());
        var frames = new NoFrames();
        using (var pack = Pack(web, frames))
        {
            var icon = pack.IconFor("fin")!;
            await Task.WhenAll(pack.FetchAsync([icon, "img/a.png"], Cancel), pack.FetchAsync([icon], Cancel));
            Assert.Equal("<svg/>", Encoding.UTF8.GetString(pack.Read(icon)));
            Assert.Equal([1], pack.Read("img/a.png"));
        }
        using var later = Pack(web);
        await later.FetchAsync([later.IconFor("fin")!], Cancel);
        Assert.Equal("https://svgs.scryfall.io/sets/fin.svg", Assert.Single(web.Requests).AbsoluteUri);
        Assert.Equal(["img/a.png"], frames.Asked);
    }

    [Fact]
    public async Task A_missing_symbol_is_no_error_and_a_lost_connection_is_tried_again()
    {
        var status = HttpStatusCode.InternalServerError;
        var web = new FakeWeb(_ => new HttpResponseMessage(status));
        using var pack = Pack(web);
        var icon = pack.IconFor("zzz")!;
        await pack.FetchAsync([icon], Cancel);
        status = HttpStatusCode.NotFound;
        await pack.FetchAsync([icon], Cancel);
        await pack.FetchAsync([icon], Cancel);
        Assert.Equal(2, web.Requests.Count);
        Assert.ThrowsAny<IOException>(() => pack.Read(icon));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("")]
    [InlineData("default")]
    public void Only_a_sets_code_leads_to_a_symbol(string set)
    {
        using var pack = Pack(new FakeWeb(_ => Svg()));
        Assert.Null(pack.IconFor(set));
        Assert.Throws<ArgumentException>(() => pack.Read("set-icons/a b.svg"));
    }
}

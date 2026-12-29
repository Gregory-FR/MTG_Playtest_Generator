using System.Net;
using Playtest.Core.Cards;
using Playtest.Services.Http;

namespace Playtest.Services.Tests.Http;

/// <summary>Answers requests from the test itself. No test ever touches the internet.</summary>
public sealed class FakeWeb(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests) Requests.Add(request.RequestUri!); // files can be asked for side by side
        return Task.FromResult(answer(request));
    }
}

public class AllowedHttpTests
{
    private static readonly HttpResponseMessage Ok = new(HttpStatusCode.OK);

    private static HttpResponseMessage RedirectTo(string address)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(address, UriKind.RelativeOrAbsolute);
        return response;
    }

    private static async Task<List<Uri>> Get(string address, Func<HttpRequestMessage, HttpResponseMessage> answer, bool refused = false)
    {
        var web = new FakeWeb(answer);
        var http = new AllowedHttp(["good.example"], web);
        var get = () => http.GetAsync(new Uri(address), TestContext.Current.CancellationToken);
        if (refused) await Assert.ThrowsAsync<OutsideServiceException>(get);
        else (await get()).Dispose();
        return web.Requests;
    }

    [Theory]
    [InlineData("https://bad.example/")]
    [InlineData("http://good.example/")]
    [InlineData("https://good.example:8443/")]
    [InlineData("https://good.example.bad.example/")]
    [InlineData("https://good.example@bad.example/")]
    [InlineData("file:///etc/passwd")]
    public async Task Other_addresses_are_never_contacted(string address) =>
        Assert.Empty(await Get(address, _ => Ok, refused: true));

    [Fact]
    public async Task A_redirect_cannot_lead_anywhere_else() =>
        Assert.Single(await Get("https://good.example/", _ => RedirectTo("https://bad.example/virus.exe"), refused: true));

    [Fact]
    public async Task Redirects_within_the_site_work() =>
        Assert.Equal("/b", (await Get("https://good.example/a", r => r.RequestUri!.AbsolutePath == "/a" ? RedirectTo("/b") : Ok))[^1].AbsolutePath);

    [Fact]
    public async Task Endless_redirects_stop() =>
        Assert.InRange((await Get("https://good.example/", _ => RedirectTo("/again"), refused: true)).Count, 2, 10);

    [Fact]
    public async Task Being_offline_gives_a_clear_message() =>
        Assert.Single(await Get("https://good.example/", _ => throw new HttpRequestException("no network"), refused: true));
}

using System.Net;
using Playtest.Core.Cards;

namespace Playtest.Services.Web;

/// <summary>
/// The only way the app reaches the internet. Each client may contact only the hosts it names,
/// over HTTPS, with no cookies, and every redirect is held to the same list.
/// </summary>
public sealed class AllowedHttp : IDisposable
{
    private const int MaxRedirects = 5;
    private readonly HttpClient _client;
    private readonly HashSet<string> _hosts;

    public AllowedHttp(IEnumerable<string> hosts, HttpMessageHandler? handler = null)
    {
        _hosts = new HashSet<string>(hosts, StringComparer.OrdinalIgnoreCase);
        _client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        }) { Timeout = TimeSpan.FromSeconds(60) };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("MtgPlaytestGenerator/0.1");
        _client.DefaultRequestHeaders.Accept.ParseAdd("*/*");
    }

    /// <summary>Headers arrive first, so a caller can stop part-way through a large body. The caller disposes the response.</summary>
    /// <exception cref="OutsideServiceException">The address isn't allowed, or the site can't be reached.</exception>
    public async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> makeRequest, CancellationToken cancel = default)
    {
        var request = makeRequest();
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            var address = request.RequestUri!;
            if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps || !address.IsDefaultPort || !_hosts.Contains(address.Host))
                throw new OutsideServiceException($"The app isn't allowed to contact {(address.IsAbsoluteUri ? address.Host : "that address")}.") { WasBlocked = true };

            HttpResponseMessage response;
            try
            {
                response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            }
            catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !cancel.IsCancellationRequested))
            {
                throw new OutsideServiceException($"{address.Host} can't be reached. Check your internet connection and try again.", e);
            }

            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } next)
                return response;
            response.Dispose();
            request = new HttpRequestMessage(HttpMethod.Get, new Uri(address, next));
        }
        throw new OutsideServiceException("That address redirected too many times.");
    }

    public Task<HttpResponseMessage> GetAsync(Uri address, CancellationToken cancel = default) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Get, address), cancel);

    public void Dispose() => _client.Dispose();
}

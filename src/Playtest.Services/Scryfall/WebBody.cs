using Playtest.Core.Cards;

namespace Playtest.Services.Scryfall;

internal static class WebBody
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>Reads a whole answer into memory, or returns null as soon as it is longer than allowed.</summary>
    /// <exception cref="OutsideServiceException">The site refused, or the connection was lost part-way.</exception>
    public static async Task<byte[]?> ReadAsync(HttpResponseMessage response, string site, long maxBytes, CancellationToken cancel)
    {
        if (!response.IsSuccessStatusCode)
            throw new OutsideServiceException($"{site} couldn't answer (error {(int)response.StatusCode}). Try again later.");

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stop.CancelAfter(Timeout);
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(stop.Token);
            using var copy = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await body.ReadAsync(chunk, stop.Token)) > 0)
            {
                if (copy.Length + read > maxBytes) return null;
                copy.Write(chunk, 0, read);
            }
            return copy.ToArray();
        }
        catch (Exception e) when (e is IOException or HttpRequestException || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new OutsideServiceException($"The connection to {site} was lost. Try again.", e);
        }
    }
}

using System.Net;
using System.Text;
using Playtest.Core.Cards;
using Playtest.Services.Web;

namespace Playtest.Services.Drives;

/// <summary>Asks Google for things and turns every way that can fail into a plain message.</summary>
internal static class DriveWeb
{
    public const string TryLater = "Google Drive is refusing requests for now, often because of too many downloads. Try again later.";

    /// <summary>Gets an answer and hands it over, allowing a set time for the whole thing.</summary>
    public static async Task<T> GetAsync<T>(
        AllowedHttp http, Uri address, TimeSpan timeAllowed, Func<HttpResponseMessage, CancellationToken, Task<T>> use, CancellationToken cancel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stop.CancelAfter(timeAllowed);
        try
        {
            using var response = await http.GetAsync(address, stop.Token);
            return await use(response, stop.Token);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new OutsideServiceException("The connection to Google Drive was lost part-way. Try again.", e);
        }
        catch (OperationCanceledException e) when (!cancel.IsCancellationRequested)
        {
            throw new OutsideServiceException("Google Drive took too long to answer. Try again later.", e);
        }
    }

    public static bool IsGone(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Unauthorized;

    public static bool IsBusy(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;

    /// <summary>Reads the whole answer, giving up on anything unreasonably long.</summary>
    /// <returns>Null if it is longer than <paramref name="maxBytes"/>.</returns>
    public static async Task<MemoryStream?> ReadAsync(HttpResponseMessage response, long maxBytes, CancellationToken cancel)
    {
        await using var body = await response.Content.ReadAsStreamAsync(cancel);
        var copy = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(chunk, cancel)) > 0)
        {
            if (copy.Length + read > maxBytes) return null;
            copy.Write(chunk, 0, read);
        }
        copy.Position = 0;
        return copy;
    }

    public static async Task<string?> ReadTextAsync(HttpResponseMessage response, int maxBytes, CancellationToken cancel) =>
        await ReadAsync(response, maxBytes, cancel) is { } text ? Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length) : null;
}

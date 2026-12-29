using System.Net;
using Playtest.Core.Cards;
using Playtest.Services.Http;

namespace Playtest.Services.Drives;

/// <summary>Lists public folders from the page Google makes for embedding them in websites. It needs no sign-in.</summary>
public sealed class PageDriveLister(AllowedHttp http, TimeSpan? pauseBeforeRetry = null) : IDriveLister
{
    public const string Host = "drive.google.com";
    private const int MaxPageBytes = 20 * 1024 * 1024;

    private static readonly TimeSpan TimeAllowed = TimeSpan.FromSeconds(60);
    private readonly TimeSpan _pause = pauseBeforeRetry ?? TimeSpan.FromSeconds(3);

    private enum Outcome { Listed, Gone, Busy }

    public async Task<DriveFolder?> ListAsync(string folderId, CancellationToken cancel = default)
    {
        var address = new Uri($"https://{Host}/embeddedfolderview?id={Uri.EscapeDataString(folderId)}#list");
        var (outcome, folder) = await AskAsync(address, cancel);
        if (outcome == Outcome.Busy)
        {
            await Task.Delay(_pause, cancel);
            (outcome, folder) = await AskAsync(address, cancel);
        }
        return outcome == Outcome.Busy ? throw new OutsideServiceException(DriveWeb.TryLater) : folder;
    }

    private async Task<(Outcome, DriveFolder?)> AskAsync(Uri address, CancellationToken cancel)
    {
        try
        {
            return await DriveWeb.GetAsync<(Outcome, DriveFolder?)>(http, address, TimeAllowed, async (response, stop) =>
            {
                if (DriveWeb.IsGone(response) || response.StatusCode == HttpStatusCode.Forbidden) return (Outcome.Gone, null);
                if (DriveWeb.IsBusy(response)) return (Outcome.Busy, null);
                var folder = response.IsSuccessStatusCode && await DriveWeb.ReadTextAsync(response, MaxPageBytes, stop) is { } html
                    ? DrivePage.Read(html)
                    : null;
                return folder is not null
                    ? (Outcome.Listed, folder)
                    : throw new OutsideServiceException("Google Drive answered in a way this app doesn't understand, so nothing was read. Google may have changed its folder pages.");
            }, cancel);
        }
        catch (OutsideServiceException e) when (e.WasBlocked)
        {
            return (Outcome.Gone, null); // a private folder sends visitors to Google's sign-in page
        }
    }
}

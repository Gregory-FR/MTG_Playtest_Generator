using System.Text.RegularExpressions;
using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Images;
using Playtest.Services.Images;
using Playtest.Services.Web;

namespace Playtest.Services.Drives;

/// <summary>Fetches images from Google Drive into the library. Each kind of fetch may contact only its own hosts.</summary>
/// <param name="previews">Allowed to contact <see cref="PreviewHosts"/>.</param>
/// <param name="files">Allowed to contact <see cref="FileHosts"/>.</param>
public sealed partial class DriveDownloads(AllowedHttp previews, AllowedHttp files, IImageLibrary library, FetchedImages fetched, ImageLimits? limits = null)
{
    public static readonly string[] PreviewHosts = [DrivePage.PreviewHost];
    public static readonly string[] FileHosts = ["drive.google.com", "drive.usercontent.google.com"];

    private const int AtOnce = 4;
    private const int MaxNoticeBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan PreviewTime = TimeSpan.FromSeconds(45), FullTime = TimeSpan.FromMinutes(5);

    private readonly long _maxBytes = (limits ?? ImageLimits.Default).MaxFileBytes;
    private readonly SharedWork<(string Id, bool FullSize), FetchedImages.Image> _work = new(AtOnce);

    /// <summary>An image fetched earlier that is still in the library.</summary>
    public FetchedImages.Image? Have(string fileId, bool fullSize) =>
        fetched.Find(fileId, fullSize) is { } image && library.Contains(image.LibraryKey) ? image : null;

    public Task<FetchedImages.Image> PreviewAsync(DriveFile file, CancellationToken cancel) =>
        RunAsync(file.Id, fullSize: false, stop => FetchPreviewAsync(file, stop), cancel);

    public Task<FetchedImages.Image> FullSizeAsync(string fileId, CancellationToken cancel) =>
        RunAsync(fileId, fullSize: true, stop => FetchFullSizeAsync(fileId, stop), cancel);

    private async Task<FetchedImages.Image> RunAsync(string id, bool fullSize, Func<CancellationToken, Task<string>> fetch, CancellationToken cancel) =>
        Have(id, fullSize) ?? await _work.RunAsync((id, fullSize), async stop =>
        {
            if (Have(id, fullSize) is { } ready) return ready; // someone else just finished it
            var image = Measure(await fetch(stop));
            fetched.Add(id, fullSize, image);
            return image;
        }, cancel);

    private async Task<string> FetchPreviewAsync(DriveFile file, CancellationToken cancel)
    {
        if (file.Preview is not { } listed || !DrivePage.IsPreviewAddress(listed))
            throw new OutsideServiceException("Google Drive has no small picture of this file. You can still pull it at full size.");

        // Google lists a tiny picture. A bigger one usually exists under the same address, but that isn't promised.
        var bigger = SizeEnding().Replace(listed, "=s800");
        if (bigger != listed && await TryPictureAsync(bigger, cancel) is { } key)
            return key;
        return await TryPictureAsync(listed, cancel)
            ?? throw new OutsideServiceException("Google Drive didn't send this picture. Choosing \"Check for new art\" in Drives may fix it.");
    }

    /// <summary>Returns null if Google answers with anything but a picture.</summary>
    private async Task<string?> TryPictureAsync(string address, CancellationToken cancel)
    {
        try
        {
            var picture = await DriveWeb.GetAsync(previews, new Uri(address), PreviewTime,
                async (response, stop) => response.IsSuccessStatusCode && !IsPage(response) ? await DriveWeb.ReadAsync(response, _maxBytes, stop) : null, cancel);
            return picture is null ? null : await library.AddAsync(new MemoryStream(picture), cancel);
        }
        catch (Exception e) when (e is ImageRejectedException or OutsideServiceException { WasBlocked: true })
        {
            return null;
        }
    }

    private async Task<string> FetchFullSizeAsync(string fileId, CancellationToken cancel)
    {
        if (!DriveLink.IsId(fileId))
            throw new OutsideServiceException("This project names a Google Drive file in a way the app doesn't recognise.");

        var address = new Uri($"https://drive.google.com/uc?export=download&id={fileId}");
        try
        {
            var file = await DriveWeb.GetAsync(files, address, FullTime, async (response, stop) =>
            {
                if (DriveWeb.IsGone(response)) throw NotShared();
                if (IsPage(response)) throw new OutsideServiceException(Explain(await DriveWeb.ReadTextAsync(response, MaxNoticeBytes, stop) ?? ""));
                if (!response.IsSuccessStatusCode) throw new OutsideServiceException(DriveWeb.TryLater);
                return await DriveWeb.ReadAsync(response, _maxBytes, stop) ?? throw new ImageRejectedException(ImageRejection.FileTooLarge);
            }, cancel);
            return await library.AddAsync(new MemoryStream(file), cancel);
        }
        catch (OutsideServiceException e) when (e.WasBlocked)
        {
            throw NotShared(); // a private file sends visitors to Google's sign-in page
        }
    }

    private static OutsideServiceException NotShared() =>
        new("Google Drive won't share this file. Its owner may have deleted it or made it private.");

    private static bool IsPage(HttpResponseMessage response) =>
        response.Content.Headers.ContentType?.MediaType is { } type && type.Contains("html", StringComparison.OrdinalIgnoreCase);

    // These pages have buttons to carry on regardless. The app never presses them.
    private static string Explain(string page) =>
        page.Contains("quota", StringComparison.OrdinalIgnoreCase)
            ? "Too many people have downloaded this file lately, so Google Drive is holding it back. Try again tomorrow."
        : page.Contains("virus", StringComparison.OrdinalIgnoreCase)
            ? "Google Drive says it can't scan this file for viruses, so the app left it alone."
        : "Google Drive sent a web page instead of this file, so it was not used. Try again later.";

    private FetchedImages.Image Measure(string key)
    {
        using var stream = library.OpenRead(key);
        var start = new byte[64];
        var read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        return ImageHeader.TryRead(start.AsSpan(0, read)) is { } header
            ? new FetchedImages.Image(key, header.Width, header.Height)
            : throw new ImageRejectedException(ImageRejection.Damaged);
    }

    [GeneratedRegex(@"=s[0-9]+\z")]
    private static partial Regex SizeEnding();
}

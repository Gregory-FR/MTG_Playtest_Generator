using System.Net;
using System.Net.Http.Headers;
using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Services.Drives;
using Playtest.Services.Images;
using Playtest.Services.Storage;
using Playtest.Services.Tests.Images;
using Playtest.Services.Tests.Web;
using Playtest.Services.Web;
using SkiaSharp;

namespace Playtest.Services.Tests.Drives;

public sealed class DriveArtFinderTests : IDisposable
{
    private const string Cards = "folder-cards", Paintings = "folder-paint";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private readonly TempFolder _folder = new();
    private Func<HttpRequestMessage, HttpResponseMessage> _answer = _ => Picture(200, 272);
    private readonly FakeWeb _web;

    public DriveArtFinderTests() => _web = new FakeWeb(r => _answer(r));

    public void Dispose() => _folder.Dispose();

    private static HttpResponseMessage Picture(int width, int height) => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(TestImages.Make(SKEncodedImageFormat.Png, width, height)) { Headers = { ContentType = new MediaTypeHeaderValue("image/png") } },
    };

    private static DriveFile File(string id, string name) => new(id, name, "", DriveFileKind.Image, DrivePages.Preview(id));

    /// <summary>A finder as it would be after starting the app.</summary>
    private async Task<DriveArtFinder> Start(params ArtSource[] sources)
    {
        var settings = new JsonSettingsStore(_folder.Path);
        if (sources.Length > 0)
        {
            await settings.SaveAsync(new AppSettings { Sources = [.. sources] }, Cancel);
            var drives = new DriveSources(_folder.Path, null!);
            await drives.SaveAsync(new DriveIndex(Cards, "Cards", DateTimeOffset.UnixEpoch)
            {
                Files = [File("image-00001", "Mossy Hollow (Neon).png"), File("shared-0001", "Mossy Hollow.png"), new("secret-0001", "Mossy Hollow.zip", "", DriveFileKind.Other)],
            }, Cancel);
            await drives.SaveAsync(new DriveIndex(Paintings, "Paintings", DateTimeOffset.UnixEpoch)
            {
                Files = [File("shared-0001", "Mossy Hollow.png"), File("image-00002", "Mossy Hollow (Ada Brushwell).png")],
            }, Cancel);
        }
        return new DriveArtFinder(settings, new DriveSources(_folder.Path, null!), new DriveDownloads(
            new AllowedHttp(DriveDownloads.PreviewHosts, _web), new AllowedHttp(DriveDownloads.FileHosts, _web),
            new FileImageLibrary(Path.Combine(_folder.Path, "Library"), new WorkerImageSanitizer()), new FetchedImages(Path.Combine(_folder.Path, "fetched.txt"))));
    }

    private Task<DriveArtFinder> StartWithBoth() =>
        Start(new ArtSource(Paintings, "My paintings", ArtSourceKind.ArtOnly), new ArtSource(Cards, "My cards", ArtSourceKind.FinishedCards));

    private static ArtRef Art(string id) => new(ArtKind.Drive, id, "x");

    [Fact]
    public async Task Art_is_listed_in_the_persons_order_and_each_file_once()
    {
        var options = await (await StartWithBoth()).FindAsync("mossy hollow", Cancel);

        Assert.Equal(["shared-0001", "image-00002", "image-00001"], options.Select(o => o.Art.Key));
        Assert.Equal([true, true, false], options.Select(o => o.NeedsFrame));
        Assert.Equal(["My paintings", "My paintings", "My cards"], options.Select(o => o.Source));
        Assert.Equal("Neon", options[2].Style);
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public async Task One_broken_list_does_not_hide_the_other_Drives()
    {
        await StartWithBoth();
        await System.IO.File.WriteAllTextAsync(Path.Combine(_folder.Path, Paintings + ".json"), "{ broken", Cancel);

        Assert.Equal(2, (await (await Start()).FindAsync("Mossy Hollow", Cancel)).Count);
    }

    [Fact]
    public async Task A_larger_preview_is_tried_first_and_remembered_after_a_restart()
    {
        var art = await (await StartWithBoth()).FetchPreviewAsync(Art("image-00001"), Cancel);

        Assert.NotNull(art.PreviewKey);
        Assert.False(art.IsReadyToPrint);
        Assert.Equal(DrivePages.Preview("image-00001", 800), Assert.Single(_web.Requests).AbsoluteUri);

        var again = await Start();
        Assert.Equal(art.PreviewKey, (await again.FetchPreviewAsync(Art("image-00001"), Cancel)).PreviewKey);
        Assert.Equal(art.PreviewKey, (await again.FindAsync("Mossy Hollow", Cancel))[2].Art.PreviewKey);
        Assert.Single(_web.Requests);
    }

    [Fact]
    public async Task The_listed_preview_is_used_if_a_larger_one_is_refused()
    {
        _answer = r => r.RequestUri!.AbsoluteUri.EndsWith("=s190", StringComparison.Ordinal) ? Picture(140, 190) : DrivePages.Html("no", HttpStatusCode.BadRequest);
        Assert.NotNull((await (await StartWithBoth()).FetchPreviewAsync(Art("image-00001"), Cancel)).PreviewKey);
        Assert.Equal(2, _web.Requests.Count);
    }

    [Theory]
    [InlineData("https://bad.example/x=s190")]
    [InlineData(null)]
    public async Task A_preview_from_anywhere_else_is_never_fetched(string? address)
    {
        await StartWithBoth();
        await new DriveSources(_folder.Path, null!).SaveAsync(new DriveIndex(Cards, "Cards", DateTimeOffset.UnixEpoch)
        {
            Files = [new("image-00001", "Mossy Hollow.png", "", DriveFileKind.Image, address)],
        }, Cancel);

        var finder = await Start();
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(Art("image-00001"), Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(Art("unknown-0001"), Cancel));
        Assert.Empty(_web.Requests);
    }

    [Fact]
    public async Task Full_size_art_follows_Googles_redirect_and_its_sharpness_is_then_known()
    {
        _answer = r => r.RequestUri!.Host == "drive.google.com"
            ? DrivePages.RedirectTo("https://drive.usercontent.google.com/download?id=image-00001&export=download")
            : Picture(819, 1114);
        var finder = await StartWithBoth();

        var art = await finder.PullFullSizeAsync(Art("image-00001"), Cancel);

        Assert.True(art.IsReadyToPrint);
        Assert.Equal("https://drive.google.com/uc?export=download&id=image-00001", _web.Requests[0].AbsoluteUri);
        var option = (await finder.FindAsync("Mossy Hollow", Cancel))[2];
        Assert.Equal((300, art.LibraryKey), (option.Dpi, option.Art.LibraryKey));
    }

    [Theory]
    [InlineData("<html>Google Drive can't scan this file for viruses. <a href='/more'>Download anyway</a>", "viruses")]
    [InlineData("<html>Quota exceeded</html>", "Too many people")]
    [InlineData("<html>Hello</html>", "web page")]
    public async Task A_page_instead_of_an_image_is_explained_and_never_clicked_through(string page, string reason)
    {
        _answer = _ => DrivePages.Html(page);
        var finder = await StartWithBoth();

        var problem = await Assert.ThrowsAsync<OutsideServiceException>(() => finder.PullFullSizeAsync(Art("image-00001"), Cancel));

        Assert.Contains(reason, problem.Message);
        Assert.Single(_web.Requests);
    }

    [Fact]
    public async Task Private_files_and_odd_ids_are_refused_plainly()
    {
        _answer = _ => DrivePages.RedirectTo("https://accounts.google.com/ServiceLogin");
        var finder = await StartWithBoth();

        Assert.Contains("private", (await Assert.ThrowsAsync<OutsideServiceException>(() => finder.PullFullSizeAsync(Art("image-00001"), Cancel))).Message);
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.PullFullSizeAsync(Art("x&confirm=t"), Cancel));
        Assert.Single(_web.Requests);
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_is_rejected_whatever_it_claims()
    {
        _answer = _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent("MZ program"u8.ToArray()) { Headers = { ContentType = new("image/png") } } };
        var finder = await StartWithBoth();

        await Assert.ThrowsAsync<ImageRejectedException>(() => finder.PullFullSizeAsync(Art("image-00001"), Cancel));
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "Library")));
    }
}

public class SharedWorkTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_same_thing_is_fetched_once_for_everyone_who_asks()
    {
        var (work, runs, finish) = (new SharedWork<string, int>(4), 0, new TaskCompletionSource<int>());
        Task<int> Ask() => work.RunAsync("a", _ => { Interlocked.Increment(ref runs); return finish.Task; }, Cancel);
        var both = Task.WhenAll(Ask(), Ask());
        finish.SetResult(7);

        Assert.All(await both, result => Assert.Equal(7, result));
        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task One_person_giving_up_does_not_stop_it_for_the_others()
    {
        var (work, started, finish) = (new SharedWork<string, int>(4), new TaskCompletionSource(), new TaskCompletionSource());
        var wasStopped = false;
        async Task<int> Fetch(CancellationToken stop)
        {
            var end = finish.Task.WaitAsync(stop); // before saying so, or the test could be over before the waiting starts
            started.TrySetResult();
            try { await end; return 1; }
            catch (OperationCanceledException) { wasStopped = true; throw; }
        }
        using CancellationTokenSource first = new(), second = new();
        var (a, b) = (work.RunAsync("a", Fetch, first.Token), work.RunAsync("a", Fetch, second.Token));
        await started.Task;

        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.False(wasStopped);

        await second.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b);

        // Asking again starts afresh, once the stopped one has ended.
        finish.SetResult();
        Assert.Equal(1, await work.RunAsync("a", Fetch, Cancel));
        Assert.True(wasStopped);
    }

    [Fact]
    public async Task Only_four_run_at_once()
    {
        var (work, now, most) = (new SharedWork<int, int>(4), 0, 0);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => work.RunAsync(i, async _ =>
        {
            var running = Interlocked.Increment(ref now);
            lock (work) most = Math.Max(most, running);
            await Task.Delay(10, Cancel);
            return Interlocked.Decrement(ref now);
        }, Cancel)));
        Assert.InRange(most, 2, 4);
    }
}

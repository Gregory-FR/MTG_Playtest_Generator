using System.Net;
using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Services.Drives;
using Playtest.Services.Tests.Http;
using Playtest.Services.Http;
using static Playtest.Services.Tests.Drives.DrivePages;

namespace Playtest.Services.Tests.Drives;

public class DriveListingTests
{
    private const string Id = "folder-0001";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static Task<DriveFolder?> List(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new PageDriveLister(new AllowedHttp([PageDriveLister.Host], new FakeWeb(answer)), TimeSpan.Zero).ListAsync(Id, Cancel);

    [Fact]
    public async Task Each_entry_keeps_its_own_details()
    {
        var folder = await List(_ => Html(Page("Vera's Cards & More",
            Folder("lands-00001", "Lands"),
            File("image-00001", "Salt & Pepper's <Day> (Ada).png"),
            File("image-00002", "No preview.png", hasPreview: false),
            Document("notes-00001", "Readme"))));

        Assert.Equal("Vera's Cards & More", folder!.Name);
        Assert.Equal(
        [
            new("lands-00001", "Lands", DriveEntryKind.Folder),
            new("image-00001", "Salt & Pepper's <Day> (Ada).png", DriveEntryKind.File, Preview("image-00001")),
            new("image-00002", "No preview.png", DriveEntryKind.File), // the file type icon is not a preview
            new("notes-00001", "Readme", DriveEntryKind.GoogleDocument),
        ], folder.Entries);
    }

    [Fact]
    public async Task Only_real_Google_addresses_inside_a_page_are_believed()
    {
        var page = Page("x",
            File("image-00001", "A.png").Replace("lh3.googleusercontent.com", "lh3.googleusercontent.com.bad.example"),
            Folder("folder-0002", "B").Replace("https://drive.google.com", "https://bad.example"));

        var entries = (await List(_ => Html(page)))!.Entries;

        Assert.Null(entries[0].Preview);
        Assert.NotEqual(DriveEntryKind.Folder, entries[1].Kind);
    }

    [Fact]
    public async Task Hidden_characters_that_disguise_a_name_are_removed() =>
        Assert.Equal("Forest gnp.exe", (await List(_ => Html(Page("x", File("image-00001", "Forest \u202Egnp.exe\u0007")))))!.Entries[0].Name);

    [Fact]
    public async Task Private_and_missing_folders_are_null()
    {
        Assert.Null(await List(_ => Html("Not found", HttpStatusCode.NotFound)));
        Assert.Null(await List(_ => RedirectTo("https://accounts.google.com/ServiceLogin")));
    }

    [Fact]
    public async Task A_page_that_makes_no_sense_is_refused()
    {
        await Assert.ThrowsAsync<OutsideServiceException>(() => List(_ => Html("<html>Something new</html>")));
        await Assert.ThrowsAsync<OutsideServiceException>(() => List(_ => Html(Page("x", """<div class="flip-entry" id="entry-1">?</div>"""))));
        Assert.Empty((await List(_ => Html(Page("Empty"))))!.Entries);
    }

    [Fact]
    public async Task A_busy_answer_is_tried_once_more()
    {
        var asked = 0;
        Assert.NotNull(await List(_ => ++asked == 1 ? Html("", HttpStatusCode.ServiceUnavailable) : Html(Page("x"))));
        await Assert.ThrowsAsync<OutsideServiceException>(() => List(_ => { asked++; return Html("", HttpStatusCode.TooManyRequests); }));
        Assert.Equal(4, asked);
    }

    private sealed class FakeLister(Dictionary<string, DriveFolder?> folders) : IDriveLister
    {
        private int _now;
        public int Most { get; private set; }
        public List<string> Asked { get; } = [];

        public async Task<DriveFolder?> ListAsync(string folderId, CancellationToken cancel = default)
        {
            lock (Asked)
            {
                Asked.Add(folderId);
                Most = Math.Max(Most, ++_now);
            }
            await Task.Delay(5, cancel);
            lock (Asked) _now--;
            return folders[folderId];
        }
    }

    private static DriveEntry Sub(string id, string name) => new(id, name, DriveEntryKind.Folder);
    private static DriveEntry Image(string id, string? name = null) => new(id, name ?? id + ".png", DriveEntryKind.File, "p");

    [Fact]
    public async Task Nested_folders_are_read_once_each_and_templates_are_left_alone()
    {
        var lister = new FakeLister(new()
        {
            ["root"] = new("Root", [Sub("a", "Lands"), Sub("t", "!Templates"), Image("1"), new("2", "fonts.zip", DriveEntryKind.File, "p"), new("3", "Fake.png", DriveEntryKind.GoogleDocument)]),
            ["a"] = new("Lands", [Sub("b", "Basics"), Sub("root", "Back to the start"), Image("4", "Photo.TIFF"), Image("1")]),
            ["b"] = new("Basics", [Sub("a", "Round again"), Sub("gone", "Private"), Image("5")]),
            ["gone"] = null,
        });

        var index = await new DriveCrawler(lister).CrawlAsync("root", cancel: Cancel);

        Assert.Equal(["a", "b", "gone", "root"], lister.Asked.Order());
        Assert.Equal([("1", ""), ("5", "Lands / Basics")], index.Usable.Select(f => (f.Id, f.Folder)));
        Assert.Equal("Basics", index.Usable.Last().FolderName);
        Assert.Equal(["2", "3", "4"], index.Skipped.Select(f => f.Id));
        Assert.All(index.Skipped, f => Assert.Null(f.Preview)); // so they can never be fetched
        Assert.Equal((1, false), (index.SkippedFolders, index.StoppedEarly));
        Assert.Equal(["Lands / Basics / Private"], index.UnreadableFolders);
    }

    [Fact]
    public async Task Limits_stop_a_huge_Drive_and_say_so()
    {
        var folders = Enumerable.Range(0, 40).ToDictionary(i => $"f{i}", i => (DriveFolder?)new DriveFolder($"f{i}", [Image($"i{i}a"), Image($"i{i}b"), Sub($"f{i + 1}", "Next")]));

        var deep = await new DriveCrawler(new FakeLister(folders), new DriveLimits { MaxDepth = 3 }).CrawlAsync("f0", cancel: Cancel);
        Assert.Equal((8, true), (deep.Files.Count, deep.StoppedEarly));

        var many = await new DriveCrawler(new FakeLister(folders), new DriveLimits { MaxFiles = 5 }).CrawlAsync("f0", cancel: Cancel);
        Assert.Equal((5, true), (many.Files.Count, many.StoppedEarly));
    }

    [Fact]
    public async Task Only_four_folders_are_asked_for_at_once_and_it_can_be_cancelled()
    {
        var folders = Enumerable.Range(0, 30).ToDictionary(i => $"s{i}", i => (DriveFolder?)new DriveFolder("s", [Image($"i{i}")]));
        folders["root"] = new("Root", [.. Enumerable.Range(0, 30).Select(i => Sub($"s{i}", $"s{i}"))]);
        var lister = new FakeLister(folders);

        Assert.Equal(30, (await new DriveCrawler(lister).CrawlAsync("root", cancel: Cancel)).Files.Count);
        Assert.InRange(lister.Most, 2, 4);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DriveCrawler(lister).CrawlAsync("root", cancel: new CancellationToken(true)));
    }

    [Fact]
    public async Task A_list_saved_while_the_old_one_is_being_opened_is_the_one_that_stays()
    {
        using var folder = new TempFolder();
        DriveIndex Index(string name, int files) => new(Id, name, DateTimeOffset.UnixEpoch)
        {
            Files = [.. Enumerable.Range(0, files).Select(i => new DriveFile($"image-{i:00000}", $"Card {i}.png", "", DriveFileKind.Image, null))],
        };
        await new DriveSources(folder.Path, null!).SaveAsync(Index("Old", 20_000), Cancel);
        var old = await System.IO.File.ReadAllBytesAsync(Assert.Single(folder.Files), Cancel);

        // Opening takes a while, and the new list has to arrive in the middle of it.
        for (var wait = 0; wait <= 400; wait += 40)
        {
            await System.IO.File.WriteAllBytesAsync(folder.Files[0], old, Cancel);
            var sources = new DriveSources(folder.Path, null!);
            var opening = sources.LoadAsync(Id, Cancel);
            await Task.Delay(wait, Cancel);
            await sources.SaveAsync(Index("New", 1), Cancel);
            await opening;
            Assert.Equal("New", (await sources.LoadAsync(Id, Cancel))!.Name);
        }
    }

    [Fact]
    public async Task Checking_reports_changes_keeps_private_folders_and_survives_failure()
    {
        using var folder = new TempFolder();
        var folders = new Dictionary<string, DriveFolder?>
        {
            [Id] = new("Mine", [Image("image-00001", "A.png"), Image("image-00002", "B.png"), Sub("folder-0002", "Lands")]),
            ["folder-0002"] = new("Lands", [Image("image-00003", "C.png")]),
        };
        var sources = new DriveSources(folder.Path, new DriveCrawler(new FakeLister(folders)));
        await sources.SaveAsync(await sources.ReadAsync(Id, cancel: Cancel), Cancel);

        folders[Id] = new("Mine", [Image("image-00001", "A2.png"), Image("image-00004", "D.png"), Sub("folder-0002", "Lands")]);
        folders["folder-0002"] = null;
        var (index, changes) = await sources.CheckAsync(Id, cancel: Cancel);

        Assert.Equal(("image-00004", "image-00002", "image-00001"), (changes.Added.Single().Id, changes.Removed.Single().Id, changes.Renamed.Single().Id));
        Assert.Contains(index.Usable, f => f.Id == "image-00003");

        folders[Id] = null;
        await Assert.ThrowsAsync<OutsideServiceException>(() => sources.CheckAsync(Id, cancel: Cancel));
        var reopened = await new DriveSources(folder.Path, new DriveCrawler(new FakeLister(folders))).LoadAsync(Id, Cancel);
        Assert.NotNull(reopened!.Problem);
        Assert.Equal(3, reopened.Usable.Count());

        await sources.ForgetAsync(Id, Cancel);
        Assert.Null(await sources.LoadAsync(Id, Cancel));
        await Assert.ThrowsAsync<ArgumentException>(() => sources.LoadAsync("../settings", Cancel));
    }
}

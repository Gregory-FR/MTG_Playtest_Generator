using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Export;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Storage;
using Playtest.UI.Pages;
using Playtest.UI.State;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Export;

public sealed class MpcFeatureTests : AppTests
{
    private readonly PretendExporter _exporter = new();
    private readonly PretendFolders _folders = new();

    public MpcFeatureTests()
    {
        Services.AddSingleton<IMpcExporter>(_exporter);
        Services.AddSingleton<IFolderPicker>(_folders);
    }

    private IRenderedComponent<Home> OpenExport(int cards)
    {
        var screen = Render<Home>();
        if (cards > 0)
            screen.InvokeAsync(() => Workspace.EditAsync(p => (p with { Back = ArtRef.PlainBack }).AddCards("Forest", cards)));
        Button(screen, "Order from MPC").Click();
        return screen;
    }

    private IRenderedComponent<Home> OpenBacks()
    {
        var screen = Render<Home>();
        screen.Find("button[aria-label=Settings]").Click();
        Button(screen, "Card back").Click();
        return screen;
    }

    private static void Upload(IRenderedComponent<Home> screen, string name) =>
        screen.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], name));

    [Fact]
    public void Exporting_shows_the_steps_and_where_the_files_are()
    {
        var screen = OpenExport(60);
        screen.Find(".dialog form").Submit();

        screen.WaitForAssertion(() => Assert.Contains("Done. 60 cards", screen.Find(".dialog").TextContent));
        Assert.Contains("/chosen/Deck MPC", screen.Find(".path").TextContent);
        Assert.Contains("Type in 60 as the number", screen.Find(".dialog > .stack .mpc-steps").TextContent);
        Assert.False(_exporter.Request!.SplitLargeOrder);
        Assert.Equal(MpcOrder.Links.Select(l => (l.Name, l.Address)), screen.FindAll(".dialog > .stack .mpc-steps a").Select(a => (a.TextContent, a.GetAttribute("href")!)));
    }

    [Fact]
    public void Problems_come_first_and_need_a_deliberate_tick()
    {
        _exporter.Problems = [new MpcProblem("Forest", 4, MpcProblemKind.NoArt)];
        var screen = OpenExport(4);
        Assert.Contains("4 × Forest: no art chosen", screen.Find(".problems").TextContent);

        screen.Find(".dialog form").Submit();
        Assert.Contains("Export anyway", screen.Find(".dialog [role=status]").TextContent);
        Assert.Null(_exporter.Request);

        screen.Find(".problems input").Change(true);
        screen.Find(".dialog form").Submit();
        Assert.NotNull(_exporter.Request);
    }

    private IRenderedComponent<Home> OpenWithPreviews(FakeFinder finder)
    {
        Services.AddSingleton<IArtFinder>(finder);
        _exporter.Problems = null; // worked out from the project
        var screen = Render<Home>();
        screen.InvokeAsync(() => Workspace.EditAsync(p => (p with { Back = ArtRef.PlainBack }).AddCards("Forest", 2) is var q ? q.SetArt(q.Cards[0].Id, FakeFinder.Option(ArtKind.Drive, "a").Art, allCopies: true) : p));
        Button(screen, "Order from MPC").Click();
        return screen;
    }

    [Fact]
    public void Full_size_art_is_fetched_before_the_pictures_are_made()
    {
        var drive = new FakeFinder(ArtKind.Drive) { Hold = new TaskCompletionSource() };
        var screen = OpenWithPreviews(drive);
        Assert.Empty(screen.FindAll(".problems"));
        Assert.Contains("downloaded first", screen.Find(".dialog").TextContent);

        screen.Find(".dialog form").Submit();
        screen.WaitForAssertion(() => Assert.Contains("Getting the full-size art", screen.Find(".dialog [role=status]").TextContent));
        Assert.Null(_exporter.Request);
        drive.Hold.SetResult();

        screen.WaitForAssertion(() => Assert.Contains("Done. 2 cards", screen.Find(".dialog").TextContent));
        Assert.All(_exporter.Request!.Project.Cards, c => Assert.True(c.Art!.IsReadyToPrint));
        Assert.Contains("a", drive.Pulls);
        Assert.Empty(screen.FindAll(".pull-banner"));
    }

    [Fact]
    public void Art_that_cant_be_fetched_stops_the_export_until_agreed()
    {
        var screen = OpenWithPreviews(new FakeFinder(ArtKind.Drive) { Failure = new OutsideServiceException("It's private.") });
        screen.Find(".dialog form").Submit();

        screen.WaitForAssertion(() => Assert.Contains("couldn't be downloaded", screen.Find(".dialog form [role=status]").TextContent));
        Assert.Contains("2 × Forest: only a small preview", screen.Find(".problems").TextContent);
        Assert.Null(_exporter.Request);

        screen.Find(".problems input").Change(true);
        screen.Find(".dialog form").Submit();
        screen.WaitForAssertion(() => Assert.NotNull(_exporter.Request));
    }

    [Fact]
    public void Fetching_full_size_art_can_be_cancelled()
    {
        var screen = OpenWithPreviews(new FakeFinder(ArtKind.Drive) { Hold = new TaskCompletionSource() });
        screen.Find(".dialog form").Submit();
        screen.WaitForElement("progress");
        Button(screen, "Cancel export").Click();
        screen.WaitForAssertion(() => Assert.Contains("No files were left behind", screen.Find(".dialog form [role=status]").TextContent));
        Assert.Null(_exporter.Request);
    }

    [Fact]
    public void Each_problem_is_a_row_with_its_count_and_reason()
    {
        _exporter.Problems =
        [
            new MpcProblem("Forest", 4, MpcProblemKind.NoArt), new MpcProblem("Island", 1, MpcProblemKind.PreviewOnly),
            new MpcProblem("Card back", 1, MpcProblemKind.PictureMissing),
        ];
        Assert.Equal(
            [
                "4 × Forest: no art chosen, so only its name will be printed",
                "1 × Island: only a small preview picture, so it may print blurry",
                "1 × Card back: its picture can't be found on this computer, so only its name will be printed",
            ],
            OpenExport(4).FindAll(".problems li").Select(row => row.TextContent));
    }

    [Fact]
    public void Too_many_cards_for_one_order_must_be_split()
    {
        var screen = OpenExport(613);
        Assert.Contains("needs 2 separate orders", screen.Find(".dialog").TextContent);
        screen.Find(".dialog form").Submit();
        Assert.Null(_exporter.Request);

        screen.Find(".dialog input[type=checkbox]").Change(true);
        screen.Find(".dialog form").Submit();
        Assert.True(_exporter.Request!.SplitLargeOrder);
    }

    [Fact]
    public void Changing_your_mind_about_the_folder_goes_back()
    {
        _folders.Folder = null;
        var screen = OpenExport(1);
        screen.Find(".dialog form").Submit();

        Assert.Null(_exporter.Request);
        Assert.NotNull(screen.Find(".dialog form"));
    }

    [Fact]
    public void A_long_export_shows_progress_ignores_stray_clicks_and_can_be_cancelled()
    {
        _exporter.Work = async (progress, cancel) =>
        {
            progress.Report(new MpcProgress(3, 10));
            await Task.Delay(Timeout.Infinite, cancel);
        };
        var screen = OpenExport(10);
        screen.Find(".dialog form").Submit();
        screen.WaitForAssertion(() => Assert.Equal("3", screen.Find("progress").GetAttribute("value")));

        screen.Find(".backdrop").Click();
        Assert.NotNull(screen.Find("progress"));

        Button(screen, "Cancel export").Click();
        screen.WaitForAssertion(() => Assert.Contains("No files were left behind", screen.Find(".dialog [role=status]").TextContent));
    }

    [Fact]
    public void A_failed_export_is_explained()
    {
        _exporter.Work = (_, _) => throw new MpcExportException("The disk is full.");
        var screen = OpenExport(1);
        screen.Find(".dialog form").Submit();
        Assert.Contains("The disk is full.", screen.Find(".dialog [role=status]").TextContent);
    }

    [Fact]
    public void An_empty_project_has_nothing_to_export() =>
        Assert.Contains("no cards", OpenExport(0).Find(".dialog").TextContent);

    [Fact]
    public void A_built_in_back_can_be_chosen_from_the_picture_and_undone()
    {
        var screen = Render<Home>();
        screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Forest")));
        Button(screen, "Show backs").Click();
        screen.Find(".back-side").Click();
        Assert.Equal(["Magic back", "Plain back", "Facets", "Waves", "Star"], screen.FindAll(".back-choice").Select(b => b.TextContent.Trim()));
        Assert.Contains("often refuses", screen.Find(".dialog").TextContent);

        Button(screen, "Star").Click();
        Assert.Equal("Star", screen.Find(".back-choice[aria-pressed=true]").TextContent.Trim());
        Assert.Equal(CardBacks.Star, Settings.Settings.DefaultBack);
        Button(screen, "Done").Click();
        Assert.Equal(CardBacks.Star, Workspace.Project.Back);

        screen.InvokeAsync(() => screen.Instance.OnShortcut("undo"));
        Assert.Equal(CardBacks.Magic, Workspace.Project.Back);
    }

    [Fact]
    public void An_uploaded_back_is_used_and_kept_for_next_time()
    {
        var screen = OpenBacks();
        Upload(screen, "Family crest.png");
        screen.WaitForAssertion(() => Assert.Equal("Family crest", Workspace.Project.Back.Label));
        Assert.Empty(screen.FindAll(".dialog .warning"));

        Button(screen, "Star").Click();
        Upload(screen, "same picture again.png");
        screen.WaitForAssertion(() => Assert.Equal("Family crest", Workspace.Project.Back.Label));
        Assert.Equal(6, screen.FindAll(".back-choice").Count);
    }

    [Fact]
    public void A_small_or_odd_shaped_back_gets_a_warning_but_is_allowed()
    {
        Images.Size = (400, 400);
        var screen = OpenBacks();
        Upload(screen, "square.png");

        screen.WaitForAssertion(() => Assert.Equal(2, screen.FindAll(".dialog .warning").Count));
        Assert.Contains("dots per inch", screen.Find(".dialog [role=status]").TextContent);
        Assert.Contains("stretched", screen.Find(".dialog [role=status]").TextContent);
        Assert.Equal("square", Workspace.Project.Back.Label);
    }

    [Fact]
    public void A_refused_picture_is_explained_and_changes_nothing()
    {
        Images.Reject = ImageRejection.NotAnImage;
        var screen = OpenBacks();
        Upload(screen, "virus.png");

        screen.WaitForAssertion(() => Assert.Contains("isn't a PNG", screen.Find(".dialog [role=status]").TextContent));
        Assert.Equal(CardBacks.Magic, Workspace.Project.Back);
    }

    private sealed class PretendExporter : IMpcExporter
    {
        public IReadOnlyList<MpcProblem>? Problems { get; set; } = [];
        public MpcExportRequest? Request { get; private set; }
        public Func<IProgress<MpcProgress>, CancellationToken, Task>? Work { get; set; }

        public IReadOnlyList<MpcProblem> Check(Project project) => Problems ??
            [.. project.Cards.Where(c => c.Art is { IsReadyToPrint: false }).GroupBy(c => c.Name).Select(g => new MpcProblem(g.Key, g.Count(), MpcProblemKind.PreviewOnly))];

        public async Task<IReadOnlyList<MpcFolder>> ExportAsync(
            MpcExportRequest request, IProgress<MpcProgress>? progress = null, CancellationToken cancel = default)
        {
            Request = request;
            if (Work is not null) await Work(progress!, cancel);
            return [new MpcFolder($"{request.ParentFolder}/Deck MPC", Math.Min(request.Project.Cards.Count, MpcOrder.MaxCards))];
        }
    }

    private sealed class PretendFolders : IFolderPicker
    {
        public string? Folder { get; set; } = "/chosen";
        public Task<string?> PickAsync(string title, CancellationToken cancel = default) => Task.FromResult(Folder);
    }
}

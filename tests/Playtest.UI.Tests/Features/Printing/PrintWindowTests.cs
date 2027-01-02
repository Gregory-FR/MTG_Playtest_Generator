using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Printing;
using Playtest.Core.Projects;
using Playtest.Core.Storage;
using Playtest.UI.Features.Printing;
using Playtest.UI.State;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Printing;

public sealed class PrintWindowTests : BunitContext
{
    private readonly FakePrinter _printer = new();
    private readonly FakeSaver _saver = new();
    private readonly FakeImages _images = new();
    private readonly FakeSettings _settings = new();
    private readonly Workspace _workspace;
    private int _closed;

    public PrintWindowTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<ISheetPrinter>(_printer);
        Services.AddSingleton<IFileSaver>(_saver);
        Services.AddSingleton<IImageLibrary>(_images);
        _workspace = new Workspace(new FakeProjects(), _settings);
    }

    private async Task<IRenderedComponent<PrintWindow>> Open(string? card = "Forest")
    {
        await _workspace.EditAsync(p => (card is null ? p : p.AddCards(card, 2)).Rename("Deck: one"));
        return Render<PrintWindow>(p => p.Add(w => w.Workspace, _workspace).Add(w => w.OnClose, () => _closed++));
    }

    private static IElement Button(IRenderedComponent<PrintWindow> window, string text) =>
        window.FindAll("button").First(b => b.TextContent.Trim() == text);

    [Fact]
    public async Task Saving_uses_the_project_name_and_the_chosen_options()
    {
        var window = await Open();
        window.Find("input[type=checkbox]").Change(true);
        window.FindAll("input[type=number]")[0].Input("1.5");
        window.Find("form").Submit();

        window.WaitForAssertion(() => Assert.Contains("Saved Deck- one.pdf", window.Find("[role=status]").TextContent));
        Assert.Equal((SheetOptions.DefaultDpi, true), (_printer.Options!.Dpi, _printer.Options.IncludeBacks));
        Assert.Equal(1.5, _printer.Project!.Cutter.BackOffsetXMm);
        Assert.Equal(1.5, _settings.Settings.DefaultCutter.BackOffsetXMm);
    }

    [Fact]
    public async Task Cards_that_would_print_badly_are_listed_but_do_not_block()
    {
        var window = await Open();
        Assert.Contains("2 × Forest: no art chosen", window.Find(".notice").TextContent);
        Assert.Contains("Actual size", window.Markup);
        Assert.False(Button(window, "Save PDF anyway").HasAttribute("disabled"));

        await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, ArtRef.PlainBack, allCopies: true));
        Assert.Empty(Render<PrintWindow>(p => p.Add(w => w.Workspace, _workspace)).FindAll(".notice"));
    }

    [Fact]
    public async Task Each_problem_is_a_row_and_backs_are_checked_only_when_they_are_printed()
    {
        ArtRef preview = new(ArtKind.Drive, "a", "A", PreviewKey: "small"), notFetched = new(ArtKind.Drive, "b", "B"), lost = new(ArtKind.Drive, "c", "C", "gone");
        _images.Removed.Add("gone");
        await _workspace.EditAsync(p => p.AddCards("Forest", 2).AddCards("Island").AddCards("island").AddCards("Swamp").AddCards("Plains"));
        ArtRef?[] art = [null, null, preview, notFetched, lost, CardBacks.Star];
        await _workspace.EditAsync(p => p with { Cards = [.. p.Cards.Zip(art, (c, a) => c with { Art = a })], Back = lost });
        await _workspace.EditAsync(p => p with { Cards = p.Cards.SetItem(5, p.Cards[5] with { Back = preview }) });

        string[] fronts = ["2 × Forest: no art chosen", "2 × Island: full-size art hasn't been downloaded", "Swamp: its art file is missing"];
        var window = Render<PrintWindow>(p => p.Add(w => w.Workspace, _workspace));
        Assert.Equal(fronts, Rows());

        window.Find("input[type=checkbox]").Change(true);
        Assert.Equal([.. fronts, "Card back: its art file is missing", "Back of Plains: full-size art hasn't been downloaded"], Rows());

        IEnumerable<string> Rows() => window.FindAll(".notice li").Select(row => row.TextContent);
    }

    [Fact]
    public async Task An_empty_project_is_explained()
    {
        var window = await Open(card: null);
        window.Find("form").Submit();
        Assert.Contains("no cards to print", window.Find("[role=status]").TextContent);
        Assert.Null(_printer.Project);
    }

    [Fact]
    public async Task A_long_export_shows_progress_and_can_be_cancelled_but_not_closed_by_accident()
    {
        _printer.WaitForever = true;
        var window = await Open();
        window.Find("form").Submit();

        window.WaitForAssertion(() => Assert.Contains("3 of 8", window.Find("[role=status]").TextContent));
        window.Find(".backdrop").Click();
        Assert.Equal(0, _closed);

        Button(window, "Cancel").Click();
        window.WaitForAssertion(() => Assert.Contains("Nothing was saved", window.Find("[role=status]").TextContent));
        window.Find(".backdrop").Click();
        Assert.Equal(1, _closed);
    }

    [Fact]
    public async Task A_file_that_cannot_be_written_is_explained_and_choosing_no_file_is_fine()
    {
        var window = await Open();
        _saver.Problem = new IOException("In use");
        window.Find("form").Submit();
        window.WaitForAssertion(() => Assert.Contains("couldn't be saved", window.Find("[role=status]").TextContent));

        (_saver.Problem, _saver.ChangesMind) = (null, true);
        window.Find("form").Submit();
        window.WaitForAssertion(() => Assert.DoesNotContain("couldn't be saved", window.Markup));
        Assert.DoesNotContain("Saved", window.Markup);
    }

    [Fact]
    public async Task Measurements_set_the_correction_and_nonsense_is_explained()
    {
        var window = await Open();
        void Measure(double across, double down)
        {
            window.FindAll(".part input")[0].Input(across.ToString(CultureInfo.InvariantCulture));
            window.FindAll(".part input")[1].Input(down.ToString(CultureInfo.InvariantCulture));
            window.Find(".part").Submit();
        }

        window.Find(".part").Submit();
        Assert.Contains("Type both lengths", window.Find(".part [role=status]").TextContent);
        Measure(120, 200);
        Assert.Contains("more than 5% out", window.Find(".part [role=status]").TextContent);
        Assert.Equal(PrinterCorrection.None, _workspace.Project.Cutter.Correction);
        Measure(150, 190.5); // makes the sheet taller than the page
        Assert.Contains("no longer fit", window.Find(".part [role=status]").TextContent);

        Measure(149, 200);
        Assert.Equal(150.0 / 149, _workspace.Project.Cutter.Correction.X, 9);
        Assert.Equal(1, _workspace.Project.Cutter.Correction.Y);

        Button(window, "Remove correction").Click();
        Assert.Equal(PrinterCorrection.None, _workspace.Project.Cutter.Correction);
    }

    [Fact]
    public async Task The_test_sheet_can_be_saved_with_no_cards()
    {
        var window = await Open(card: null);
        Button(window, "Save test sheet").Click();
        window.WaitForAssertion(() => Assert.Contains("Saved Printer test sheet, US Letter.pdf", window.Find("[role=status]").TextContent));
        Assert.Equal(PaperSize.Letter, _printer.TestPaper);
    }

    private sealed class FakePrinter : ISheetPrinter
    {
        public Project? Project { get; private set; }
        public SheetOptions? Options { get; private set; }
        public PaperSize? TestPaper { get; private set; }
        public bool WaitForever { get; set; }

        public Task WriteSheetsAsync(
            Project project, SheetOptions options, Stream pdf, IProgress<SheetProgress>? progress = null, CancellationToken cancel = default)
        {
            (Project, Options) = (project, options);
            progress?.Report(new SheetProgress(3, 8));
            return WaitForever ? Task.Delay(Timeout.Infinite, cancel) : Task.CompletedTask;
        }

        public Task WriteTestSheetAsync(PaperSize paper, Stream pdf, CancellationToken cancel = default)
        {
            TestPaper = paper;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_saved_PDF_says_where_it_is_and_in_a_browser_can_be_opened()
    {
        var window = await Open();
        window.Find("form").Submit();
        window.WaitForAssertion(() => Assert.Equal(Path.Combine("Exports", "Deck- one.pdf"), window.Find(".saved .path").TextContent));
        Assert.Empty(window.FindAll(".saved a"));

        _saver.Link = "/exports/Deck-%20one.pdf";
        window.Find("form").Submit();
        window.WaitForAssertion(() => Assert.Equal("/exports/Deck-%20one.pdf", window.Find(".saved a").GetAttribute("href")));

        _saver.Problem = new IOException("In use");
        window.Find("form").Submit();
        window.WaitForAssertion(() => Assert.Contains("couldn't be saved", window.Find("[role=status]").TextContent));
        Assert.Empty(window.FindAll(".saved"));
    }

    private sealed class FakeSaver : IFileSaver
    {
        public Exception? Problem { get; set; }
        public bool ChangesMind { get; set; }
        public string? Link { get; set; }

        public async Task<SavedCopy?> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default)
        {
            if (ChangesMind) return null;
            await write(new MemoryStream(), cancel);
            return Problem is null ? new SavedCopy(Path.Combine("Exports", suggestedName), Link) : throw Problem;
        }
    }
}

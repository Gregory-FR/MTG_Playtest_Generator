using System.Security.Cryptography;
using System.Text;
using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.Components;
using Playtest.UI.Features;

namespace Playtest.UI.Tests;

/// <summary>Offers invented art without going online.</summary>
internal sealed class FakeFinder(ArtKind kind, params ArtOption[] options) : IArtFinder
{
    public int Order { get; init; } = (int)kind;
    public Exception? Failure { get; set; }
    public TaskCompletionSource? Hold { get; set; }
    public List<string> Previews { get; } = [];
    public List<string> Pulls { get; } = [];

    public static ArtOption Option(ArtKind kind, string key, bool needsFrame = false) =>
        new(new ArtRef(kind, key, $"Style {key}"), $"Style {key}", "Somewhere") { NeedsFrame = needsFrame };

    public bool Handles(ArtRef art) => art.Kind == kind;

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) =>
        Failure is null ? Task.FromResult<IReadOnlyList<ArtOption>>(options) : Task.FromException<IReadOnlyList<ArtOption>>(Failure);

    public Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default)
    {
        Previews.Add(art.Key);
        // The card back has one size, which is good enough for both.
        return Task.FromResult(art with { PreviewKey = Hash(art.Key), LibraryKey = art.IsSameArt(CardBacks.Magic) ? Hash(art.Key) : art.LibraryKey });
    }

    public async Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default)
    {
        Pulls.Add(art.Key);
        if (Hold is not null) await Hold.Task.WaitAsync(cancel);
        return Failure is null ? art with { LibraryKey = Hash("full" + art.Key) } : throw Failure;
    }

    /// <summary>The art the card had when this was last asked.</summary>
    public ArtRef? LastCurrent { get; private set; }

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        LastCurrent = current;
        return FindAsync(cardName, cancel);
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

internal sealed class EmptyLibrary : IImageLibrary
{
    public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
    public bool Contains(string key) => false;
    public Stream OpenRead(string key) => throw new FileNotFoundException();
}

public sealed class ArtChooserTests : BunitContext
{
    private readonly FakeProjects _projects = new();
    private readonly FakeFinder _drive = new(ArtKind.Drive,
        FakeFinder.Option(ArtKind.Drive, "a"), FakeFinder.Option(ArtKind.Drive, "b"), FakeFinder.Option(ArtKind.Drive, "bare", needsFrame: true));
    private readonly FakeFinder _frames = new(ArtKind.Frame, FakeFinder.Option(ArtKind.Frame, "f"), FakeFinder.Option(ArtKind.Frame, "f2"));
    private readonly FakeFinder _web = new(ArtKind.Scryfall, FakeFinder.Option(ArtKind.Scryfall, "s"));

    public ArtChooserTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        foreach (var script in new[] { "shortcuts", "art", "gallery" })
            JSInterop.SetupModule($"./_content/Playtest.UI/{script}.js").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IProjectStore>(_projects);
        Services.AddSingleton<ISettingsStore>(new FakeSettings());
        Services.AddSingleton<ICardRenderer>(new FakeRenderer());
        Services.AddSingleton<IImageLibrary>(new EmptyLibrary());
        Services.AddSingleton<IArtFinder>(_web); // registered out of order on purpose
        Services.AddSingleton<IArtFinder>(_drive);
        Services.AddScreenFakes();
        Services.AddPlaytestUi();
    }

    private Workspace Workspace => Services.GetRequiredService<Workspace>();
    private string?[] Keys => [.. Workspace.Project.Cards.Select(c => c.Art?.Key)];

    private IRenderedComponent<MainScreen> Start(int copies, Action<ComponentParameterCollectionBuilder<MainScreen>>? set = null)
    {
        var screen = Render<MainScreen>(set ?? (_ => { }));
        screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Mossy Hollow", copies).AddCards("Ember Warden")));
        return screen;
    }

    private static Task Open(IRenderedComponent<MainScreen> screen, int card = 0) => screen.InvokeAsync(() =>
        screen.FindComponent<ArtChooser>().Instance.OpenPopup(screen.FindAll("[data-card]")[card].GetAttribute("data-card")!, 10, 10, false));

    private static Task Step(IRenderedComponent<MainScreen> screen, int by) =>
        screen.InvokeAsync(() => screen.FindComponent<ArtChooser>().Instance.Step(by));

    private static IElement Button(IRenderedComponent<MainScreen> screen, string text) =>
        screen.FindAll("button").Last(b => b.TextContent.Trim() == text);

    [Fact]
    public async Task Arrows_change_the_sheet_at_once_and_one_undo_brings_every_copy_back()
    {
        var screen = Start(3);
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[1].Id, FakeFinder.Option(ArtKind.Drive, "b").Art)));
        await Open(screen);
        Assert.Equal("– / 4", screen.Find(".art-count").TextContent);

        screen.Find("[aria-label='Next art']").Click();
        Assert.Equal(["a", "b", null, null], Keys);
        Assert.Equal("1 / 4", screen.Find(".art-count").TextContent);

        screen.Find(".art-popup input[type=checkbox]").Change(true);
        Assert.Equal(["a", "a", "a", null], Keys);
        await Step(screen, 1);
        await Step(screen, 1);
        Assert.Equal(["bare", "bare", "bare", null], Keys);
        Assert.Empty(screen.FindAll(".dialog")); // no confirmation

        await screen.InvokeAsync(Workspace.UndoAsync);
        Assert.Equal([null, "b", null, null], Keys);
    }

    [Fact]
    public async Task Each_visit_to_the_popup_undoes_on_its_own_and_the_arrows_wrap()
    {
        var screen = Start(1);
        await Open(screen);
        await Step(screen, 1);
        await Open(screen);
        await Step(screen, -1);
        Assert.Equal("s", Keys[0]);

        await screen.InvokeAsync(Workspace.UndoAsync);
        Assert.Equal("a", Keys[0]);
    }

    [Fact]
    public async Task Frames_are_one_press_away_and_have_their_own_part_of_the_gallery()
    {
        Services.AddSingleton<IArtFinder>(_frames);
        var screen = Start(1);
        await Open(screen);
        for (var i = 0; i < 4; i++) await Step(screen, 1); // onto the Scryfall art, which the frames have to be looked up for again
        Assert.Equal("s", Keys[0]);

        Button(screen, "Try other frames").Click();
        screen.WaitForAssertion(() => Assert.Equal("f", Keys[0]));
        Button(screen, "Back to printings").Click(); // in the same place, so the popup keeps its size
        screen.WaitForAssertion(() => Assert.Equal("s", Keys[0]));
        Button(screen, "Try other frames").Click();
        screen.WaitForAssertion(() => Assert.Equal("f", Keys[0]));
        Assert.Equal("Scryfall:s", $"{_frames.LastCurrent?.Kind}:{_frames.LastCurrent?.Key}");

        screen.Find(".art-count").Click();
        Assert.Equal("Other frames for this art", Assert.Single(screen.FindAll(".art-group")).TextContent);
        Assert.Equal("Frame:f", screen.Find(".art-group").NextElementSibling!.GetAttribute("data-art"));
    }

    [Fact]
    public async Task The_all_copies_box_needs_copies_and_starts_unticked()
    {
        var screen = Start(2);
        await Open(screen);
        Assert.Contains("Change all 2 copies", screen.Find(".art-popup").TextContent);
        Assert.False(screen.Find(".art-popup input").HasAttribute("checked"));
        screen.Find(".art-popup input").Change(true);

        await Open(screen);
        Assert.False(screen.Find(".art-popup input").HasAttribute("checked"));

        await Open(screen, card: 2);
        Assert.Empty(screen.FindAll(".art-popup input"));
    }

    [Fact]
    public async Task The_picture_shown_is_kept_with_the_project_without_an_extra_undo_step()
    {
        var screen = Start(1);
        await Open(screen);
        await Step(screen, 1);

        Assert.NotNull(Workspace.Project.Cards[0].Art!.PreviewKey);
        Assert.Contains("b", _drive.Previews); // the next one is made ready
        await screen.InvokeAsync(Workspace.UndoAsync);
        Assert.Null(Keys[0]);
    }

    [Fact]
    public async Task A_source_that_fails_leaves_a_notice_and_the_rest_still_show()
    {
        _web.Failure = new OutsideServiceException("The other site can't be reached.");
        var screen = Start(1);
        await Open(screen);

        Assert.Equal("– / 3", screen.Find(".art-count").TextContent);
        Assert.Contains("can't be reached", screen.Find(".art-popup .warning").TextContent);
    }

    [Fact]
    public async Task Art_no_source_knows_stays_in_the_list_so_it_can_be_returned_to()
    {
        var screen = Start(1);
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, new ArtRef(ArtKind.Upload, "mine", "My photo", new string('a', 64)))));
        await Open(screen);
        Assert.Equal("1 / 5", screen.Find(".art-count").TextContent);

        await Step(screen, 1);
        await Step(screen, -1);

        Assert.Equal("mine", Keys[0]);
    }

    [Fact]
    public async Task The_popup_goes_away_with_its_card_and_under_other_windows()
    {
        var screen = Start(2);
        await Open(screen);
        screen.Find(".remove").Click();
        Assert.Empty(screen.FindAll(".art-popup"));

        await Open(screen);
        Assert.Single(screen.FindAll(".art-popup"));
        screen.Find("button[aria-label=Settings]").Click();
        Button(screen, "Paper and cutter").Click();
        Assert.Empty(screen.FindAll(".art-popup"));
        await Open(screen);
        Assert.Empty(screen.FindAll(".art-popup"));
    }

    [Fact]
    public async Task The_gallery_shows_everything_outlines_the_choice_and_asks_about_copies()
    {
        var screen = Start(3);
        await Open(screen);
        await Step(screen, 1); // now the copies differ
        screen.Find(".art-count").Click();

        Assert.Empty(screen.FindAll(".art-popup"));
        Assert.Equal(["Style a", "Style b", "Style bare", "Style s"], screen.FindAll(".art-tile strong").Select(t => t.TextContent));
        Assert.Equal("Style a", screen.Find(".art-tile.chosen strong").TextContent);
        Assert.Single(screen.FindAll(".art-tile .art-badge"));

        screen.FindAll(".art-tile")[1].Click();
        Assert.Contains("Change just this one, or all 3 copies?", screen.Markup);
        Assert.Contains("already have different art", screen.Markup);
        Button(screen, "Cancel").Click();
        Assert.Equal(["a", null, null, null], Keys);

        screen.FindAll(".art-tile")[1].Click();
        Button(screen, "Just this one").Click();
        Assert.Equal(["b", null, null, null], Keys);
        Assert.Empty(screen.FindAll(".dialog"));

        await Open(screen);
        screen.Find(".art-count").Click();
        screen.FindAll(".art-tile")[3].Click();
        Button(screen, "All 3 copies").Click();
        Assert.Equal(["s", "s", "s", null], Keys);
    }

    [Fact]
    public async Task Gallery_pictures_are_only_fetched_once_in_view()
    {
        var screen = Start(1);
        await Open(screen);
        screen.Find(".art-count").Click();
        Assert.Empty(_drive.Previews);

        await screen.InvokeAsync(() => screen.FindComponent<ArtGallery>().Instance.OnVisible(["Drive:b"]));

        Assert.Equal(["b"], _drive.Previews);
        Assert.Single(screen.FindAll(".art-tile img"));
        await screen.InvokeAsync(() => screen.FindComponent<ArtGallery>().Instance.OnVisible([]));
        Assert.Empty(screen.FindAll(".art-tile img"));
    }

    [Fact]
    public async Task A_single_copy_changes_without_a_question_and_bare_art_is_handed_on_for_a_frame()
    {
        AddCreator();
        var screen = Start(1);
        await Open(screen);
        screen.Find(".art-count").Click();
        screen.FindAll(".art-tile")[2].Click();

        Assert.Equal("bare", Keys[0]);
        var start = screen.WaitForElement(".cc-picture") is not null ? screen.FindComponent<CreateCardWindow>().Instance.Start! : null!;
        Assert.Equal((Workspace.Project.Cards[0].Id, false, "bare", CardName(0)), (start.ReplaceCardId, start.ReplaceAllCopies, start.Art!.Key, start.CardName));
        screen.Find(".dialog [aria-label=Close]").Click(); // the plain art stays
        Assert.Equal("bare", Keys[0]);
    }

    [Fact]
    public async Task Framing_from_the_popup_with_all_copies_ticked_frames_them_all_with_full_size_art()
    {
        AddCreator();
        var screen = Start(3);
        await Open(screen);
        await screen.InvokeAsync(() => screen.FindComponent<ArtChooser>().Instance.Step(-1)); // wraps to the last one, from the web
        while (Keys[0] != "bare") await screen.InvokeAsync(() => screen.FindComponent<ArtChooser>().Instance.Step(-1));
        screen.Find(".art-popup input[type=checkbox]").Change(true);
        Button(screen, "Add a frame").Click();
        screen.WaitForElement(".cc-picture");

        await screen.InvokeAsync(() => Button(screen, "Pull full-size art").Click());
        screen.WaitForAssertion(() => Assert.DoesNotContain("Only a small preview", screen.Markup));
        Assert.Equal(["bare"], _drive.Pulls);
        await screen.InvokeAsync(() => screen.Find(".cc-foot form").Submit());

        screen.WaitForAssertion(() => Assert.Empty(screen.FindAll(".cc")));
        Assert.All(Workspace.Project.Cards.Take(3), c => Assert.Equal(ArtKind.Custom, c.Art!.Kind));
        Assert.Single(Workspace.Project.Cards.Take(3).Select(c => c.Art!.LibraryKey).Distinct());
        Assert.NotEqual(ArtKind.Custom, Workspace.Project.Cards[3].Art?.Kind);
    }

    private string CardName(int index) => Workspace.Project.Cards[index].Name;

    private void AddCreator()
    {
        JSInterop.SetupModule("./_content/Playtest.UI/creator.js").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<Playtest.Core.Creator.ICustomCardRenderer>(new Creator.FakeCreatorRenderer());
        Services.AddSingleton<Playtest.Core.Creator.ICustomCardStore>(new Creator.FakeCards());
        Services.AddSingleton<IImageLibrary>(new Creator.FakeImages());
    }

    [Fact]
    public async Task Full_size_art_is_pulled_once_per_picture_and_keeps_edits_made_meanwhile()
    {
        var screen = Start(3);
        Assert.DoesNotContain(screen.FindAll("button"), b => b.TextContent == "Pull full-size art");
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, FakeFinder.Option(ArtKind.Drive, "a").Art, allCopies: true)));
        _drive.Hold = new TaskCompletionSource();

        Button(screen, "Pull full-size art").Click();
        Assert.Contains("0 of 1", screen.Find(".pull-banner").TextContent);
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, FakeFinder.Option(ArtKind.Drive, "b").Art).AddCards("New")));
        _drive.Hold.SetResult();

        screen.WaitForAssertion(() => Assert.Contains("All full-size art is here", screen.Find(".pull-banner").TextContent));
        Assert.Equal(["a"], _drive.Pulls);
        Assert.Equal(["b", "a", "a", null, null], Keys);
        Assert.Equal([false, true, true], Workspace.Project.Cards.Take(3).Select(c => c.Art!.IsReadyToPrint));
        Assert.Equal(1, Services.GetRequiredService<FullSizePull>().CardsWaiting);
    }

    [Fact]
    public async Task Pull_failures_are_listed_by_card_and_it_can_be_cancelled()
    {
        var screen = Start(1);
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p
            .SetArt(p.Cards[0].Id, FakeFinder.Option(ArtKind.Drive, "a").Art)
            .SetArt(p.Cards[1].Id, new ArtRef(ArtKind.Custom, "lost", "Lost"))));
        _drive.Failure = new OutsideServiceException("It's private.");
        Button(screen, "Pull full-size art").Click();

        var failures = screen.FindAll(".pull-banner li").Select(f => f.TextContent).ToArray();
        Assert.Equal(2, failures.Length);
        Assert.Contains(failures, f => f.Contains("Mossy Hollow") && f.Contains("private"));
        Assert.Contains(failures, f => f.Contains("Ember Warden"));

        (_drive.Failure, _drive.Hold) = (null, new TaskCompletionSource());
        Button(screen, "Pull full-size art").Click();
        Button(screen, "Cancel").Click();
        screen.WaitForAssertion(() => Assert.Contains("Stopped", screen.Find(".pull-banner").TextContent));
        Button(screen, "OK").Click();
        Assert.Empty(screen.FindAll(".pull-banner"));
    }
}

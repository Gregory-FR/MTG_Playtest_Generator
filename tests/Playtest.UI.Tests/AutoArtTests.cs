using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.Components;
using Playtest.UI.Features;

namespace Playtest.UI.Tests;

public sealed class AutoArtTests : BunitContext
{
    private readonly FakeFinder _drive = new(ArtKind.Drive, FakeFinder.Option(ArtKind.Drive, "d"), FakeFinder.Option(ArtKind.Drive, "d2"));
    private readonly FakeFinder _web = new(ArtKind.Scryfall, FakeFinder.Option(ArtKind.Scryfall, "s"), FakeFinder.Option(ArtKind.Scryfall, "s2")) { Order = 0 };

    private Workspace Workspace => Services.GetRequiredService<Workspace>();
    private AutoArt Auto => Services.GetRequiredService<AutoArt>();
    private string?[] Keys => [.. Workspace.Project.Cards.Select(c => c.Art?.Key)];

    private void Use(params IArtFinder[] finders)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        foreach (var script in new[] { "shortcuts", "art", "gallery" })
            JSInterop.SetupModule($"./_content/Playtest.UI/{script}.js").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IProjectStore>(new FakeProjects());
        Services.AddSingleton<ISettingsStore>(new FakeSettings());
        Services.AddSingleton<ICardRenderer>(new FakeRenderer());
        Services.AddSingleton<ICardDatabase>(new FakeCardDatabase());
        Services.AddSingleton<IImageLibrary>(new FakeImages());
        foreach (var finder in finders) Services.AddSingleton(finder);
        Services.AddScreenFakes();
        Services.AddPlaytestUi();
    }

    [Fact]
    public void Cards_added_by_name_start_with_what_the_popup_counts_as_1()
    {
        Use(_drive, _web); // registered out of order on purpose
        var screen = Render<MainScreen>();
        screen.Find("#add-card").Input("Mossy Hollow");
        screen.Find(".add-panel form").Submit();

        screen.WaitForAssertion(() => Assert.Equal(["s"], Keys));
        screen.WaitForAssertion(() => Assert.NotNull(Workspace.Project.Cards[0].Art!.PreviewKey));
        Assert.Empty(_drive.Previews); // Drives are only for choosing from
        Assert.Empty(_web.Pulls); // full size is still only pulled when asked for

        screen.InvokeAsync(Workspace.UndoAsync);
        Assert.Empty(Workspace.Project.Cards); // one undo, not one for the art and one for the card
    }

    [Fact]
    public void The_card_backs_picture_arrives_by_itself()
    {
        Use(_web);
        var screen = Render<MainScreen>();
        screen.WaitForAssertion(() => Assert.NotNull(Workspace.Project.Back.PreviewKey));
        screen.WaitForAssertion(() => Assert.NotNull(screen.Find("#card-back")));
        Assert.False(Workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task Chosen_art_is_kept_and_every_blank_copy_is_filled()
    {
        Use(_web);
        await Workspace.EditAsync(p => p.AddCards("Mossy Hollow", 3));
        await Workspace.EditAsync(p => p.SetArt(p.Cards[1].Id, FakeFinder.Option(ArtKind.Scryfall, "mine").Art));
        await Auto.RunAsync();
        Assert.Equal(["s", "mine", "s"], Keys);
    }

    [Fact]
    public async Task A_card_Scryfall_does_not_have_gets_the_next_source()
    {
        Use(new FakeFinder(ArtKind.Scryfall) { Order = 0 }, _drive);
        await Workspace.EditAsync(p => p.AddCards("Family Card"));
        await Auto.RunAsync();
        Assert.Equal(["d"], Keys);
    }

    [Fact]
    public async Task A_card_with_no_art_anywhere_says_so()
    {
        Use(new FakeFinder(ArtKind.Scryfall));
        var screen = Render<MainScreen>();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Nobody Knows Me")));
        await screen.InvokeAsync(Auto.RunAsync);
        Assert.Equal([null], Keys);
        Assert.Null(Auto.Problem);
        screen.WaitForAssertion(() => Assert.Contains("No art found for Nobody Knows Me.", screen.Find(".banner").TextContent));

        await screen.InvokeAsync(Auto.DismissNotFound);
        Assert.Empty(screen.FindAll(".banner"));
    }

    [Fact]
    public async Task Look_again_finds_art_that_has_turned_up_since()
    {
        var empty = new FakeFinder(ArtKind.Drive);
        var late = new LateFinder();
        Use(empty, late);
        await Workspace.EditAsync(p => p.AddCards("Mossy Hollow"));
        await Auto.RunAsync();
        Assert.Equal(["Mossy Hollow"], Auto.NotFound);

        late.Has = true;
        await Auto.TryAgainAsync();
        Assert.Equal(["late"], Keys);
        Assert.Empty(Auto.NotFound);
    }

    [Fact]
    public async Task A_card_added_while_pictures_are_loading_gets_art_too()
    {
        var slow = new LateFinder { Has = true, Loading = new TaskCompletionSource() };
        Use(slow);
        await Workspace.EditAsync(p => p.AddCards("Mossy Hollow"));
        var first = Auto.RunAsync();
        await Workspace.EditAsync(p => p.AddCards("Ember Warden"));
        var second = Auto.RunAsync();
        Assert.Equal(["late", "late"], Keys);

        slow.Loading.SetResult();
        await Task.WhenAll(first, second);
    }

    [Fact]
    public async Task While_Scryfall_is_away_a_card_waits_and_does_not_take_Drive_art()
    {
        Use(_drive, _web);
        _web.Failure = new OutsideServiceException("Scryfall can't be reached.");
        await Workspace.EditAsync(p => p.AddCards("Mossy Hollow"));
        await Auto.RunAsync();
        Assert.Equal([null], Keys);

        _web.Failure = null;
        await Auto.RunAsync();
        Assert.Equal(["s"], Keys);
        Assert.Null(Auto.Problem);
    }

    [Fact]
    public async Task A_picture_that_fails_at_first_is_fetched_again_without_being_asked()
    {
        var shaky = new LateFinder { Has = true, Failures = 1 };
        Use(shaky);
        await Workspace.EditAsync(p => p.AddCards("Mossy Hollow"));
        await Auto.RunAsync();
        Assert.Equal("p", Workspace.Project.Cards[0].Art!.PreviewKey);
        Assert.Null(Auto.Problem);
    }

    [Fact]
    public async Task A_picture_that_keeps_failing_says_why_and_can_be_tried_again()
    {
        var shaky = new LateFinder { Has = true, Failures = 3 };
        Use(shaky);
        await Workspace.EditAsync(p => p.AddCards("Mossy Hollow"));
        await Auto.RunAsync();
        Assert.Equal("The pictures can't be reached.", Auto.Problem);
        Assert.Null(Workspace.Project.Cards[0].Art!.PreviewKey);

        await Auto.RunAsync(); // what Try again does
        Assert.Equal("p", Workspace.Project.Cards[0].Art!.PreviewKey);
    }

    private sealed class LateFinder : IArtFinder
    {
        public bool Has { get; set; }
        public int Failures { get; set; }
        public TaskCompletionSource? Loading { get; init; }
        public int Order => 50;
        public bool Handles(ArtRef art) => true;
        public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) =>
            Task.FromResult<IReadOnlyList<ArtOption>>(Has ? [FakeFinder.Option(ArtKind.Scryfall, "late")] : []);
        public async Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default)
        {
            if (Failures-- > 0) throw new OutsideServiceException("The pictures can't be reached.");
            if (Loading is not null) await Loading.Task;
            return art with { PreviewKey = "p" };
        }
        public Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default) => Task.FromResult(art);
    }

    [Fact]
    public async Task Being_offline_is_explained_and_can_be_tried_again()
    {
        Use(_web);
        _web.Failure = new OutsideServiceException("Scryfall can't be reached.");
        var screen = Render<MainScreen>();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Mossy Hollow").AddCards("Ember Warden")));
        await screen.InvokeAsync(Auto.RunAsync);
        Assert.Contains("Scryfall can't be reached.", screen.Find(".banner").TextContent);

        _web.Failure = null;
        screen.FindAll("button").Single(b => b.TextContent == "Try again").Click();
        screen.WaitForAssertion(() => Assert.Equal(["s", "s"], Keys));
        screen.WaitForAssertion(() => Assert.DoesNotContain("no art yet.", screen.FindAll(".banner").Select(b => b.TextContent)));
    }
}

using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.Components;
using Playtest.UI.Features;
using Playtest.UI.Features.Creator;
using Playtest.UI.Tests.Creator;

namespace Playtest.UI.Tests;

public sealed class CardMenuTests : BunitContext
{
    private readonly FakeRemaker _remaker = new();
    private readonly FakeImages _images = new();
    private readonly Creator.FakeCards _made = new();

    public CardMenuTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        foreach (var script in new[] { "shortcuts", "art", "gallery", "creator" })
            JSInterop.SetupModule($"./_content/Playtest.UI/{script}.js").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IProjectStore>(new FakeProjects());
        Services.AddSingleton<ISettingsStore>(new FakeSettings());
        Services.AddSingleton<ICardRenderer>(new FakeRenderer());
        Services.AddSingleton<ICustomCardRenderer>(new FakeCreatorRenderer());
        Services.AddSingleton<ICustomCardStore>(_made);
        Services.AddSingleton<IImageLibrary>(_images);
        Services.AddSingleton<IArtFinder>(new FakeFinder(ArtKind.Frame, FakeFinder.Option(ArtKind.Frame, "f")));
        Services.AddSingleton<ICardRemaker>(_remaker);
        Services.AddScreenFakes();
        Services.AddPlaytestUi();
    }

    private Workspace Workspace => Services.GetRequiredService<Workspace>();
    private string?[] Keys => [.. Workspace.Project.Cards.Select(c => c.Art?.Key)];

    private IRenderedComponent<MainScreen> Start(int copies = 2)
    {
        var screen = Render<MainScreen>();
        screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Mizzium Mortars", copies)));
        return screen;
    }

    private Task Ask(IRenderedComponent<MainScreen> screen, Action<ArtChooser, string> ask) =>
        screen.InvokeAsync(() => ask(screen.FindComponent<ArtChooser>().Instance, Workspace.Project.Cards[0].Id.ToString()));

    private Task OpenMenu(IRenderedComponent<MainScreen> screen) => Ask(screen, (c, id) => c.OpenMenu(id, 10, 10));

    private static IElement Item(IRenderedComponent<MainScreen> screen, string text) =>
        screen.FindAll(".card-menu button").Single(b => b.TextContent.StartsWith(text, StringComparison.Ordinal));

    // The sheet under an open menu closes it on a click, so a menu below that sheet can't be used at all.
    [Fact]
    public void The_menu_lies_above_the_sheet_that_closes_it()
    {
        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "app.css"));
        int Layer(string rule) => int.Parse(Regex.Match(css, $@"^\.{rule} \{{[^}}]*z-index: (\d+)", RegexOptions.Multiline).Groups[1].Value);

        Assert.True(Layer("menu-items") > Layer("menu-shade"));
        Assert.DoesNotMatch(@"\.card-menu \{[^}]*z-index", css);
    }

    [Fact]
    public async Task Full_art_goes_on_one_card_or_all_copies_and_undoes_in_one_go()
    {
        var screen = Start();
        await OpenMenu(screen);
        await Item(screen, "Make it full art").ClickAsync(new());
        screen.WaitForAssertion(() => Assert.Equal(["full", null], Keys));
        Assert.NotNull(Workspace.Project.Cards[0].Art!.PreviewKey);
        Assert.Empty(screen.FindAll(".card-menu"));

        await screen.InvokeAsync(Workspace.UndoAsync);
        await OpenMenu(screen);
        screen.Find(".card-menu input[type=checkbox]").Change(true);
        await Item(screen, "Make it full art").ClickAsync(new());
        screen.WaitForAssertion(() => Assert.Equal(["full", "full"], Keys));
        await screen.InvokeAsync(Workspace.UndoAsync);
        Assert.Equal([null, null], Keys);
    }

    [Fact]
    public async Task My_own_picture_can_be_chosen_from_the_menu()
    {
        var screen = Start();
        await OpenMenu(screen);
        screen.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("my picture", "me.png"));
        screen.WaitForAssertion(() => Assert.Equal(["own key1", null], Keys));
        Assert.Equal("my picture", _images.Images["key1"]);
    }

    [Fact]
    public async Task A_picture_dropped_on_a_card_becomes_its_art_at_once()
    {
        var screen = Start();
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("dropped")));
        screen.WaitForAssertion(() => Assert.Equal(["own key1", null], Keys));
        Assert.Equal("dropped", _images.Images["key1"]);
        screen.WaitForAssertion(() => Assert.Empty(screen.FindAll(".card-menu")));
    }

    [Fact]
    public async Task What_can_not_be_used_is_explained_and_changes_nothing()
    {
        var screen = Start();
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, null));
        screen.WaitForAssertion(() => Assert.Contains("wasn't a picture file", screen.Find(".card-menu .warning").TextContent));
        Assert.False(Item(screen, "Make it full art").HasAttribute("disabled"));

        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("x") { Length = ImageLimits.Default.MaxFileBytes + 1 }));
        screen.WaitForAssertion(() => Assert.DoesNotContain("wasn't", screen.Find(".card-menu .warning").TextContent));

        _images.Reject = ImageRejection.NotAnImage;
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("virus")));
        screen.WaitForAssertion(() => Assert.Contains(new ImageRejectedException(ImageRejection.NotAnImage).Message, screen.Find(".card-menu").TextContent));

        _remaker.Problem = "No real card";
        await OpenMenu(screen);
        await Item(screen, "Make it full art").ClickAsync(new());
        screen.WaitForAssertion(() => Assert.Contains("No real card", screen.Find(".card-menu .warning").TextContent));
        Assert.Equal([null, null], Keys);
        Assert.False(Workspace.Project.Cards.Count != 2);
    }

    [Fact]
    public async Task Any_card_can_be_opened_in_the_creator_as_it_is()
    {
        var screen = Start();
        await OpenMenu(screen);
        await Item(screen, "Open in the card creator").ClickAsync(new());
        var start = screen.WaitForComponent<CreateCardWindow>().Instance.Start!;
        Assert.Equal(("Mizzium Mortars", "real-show", Workspace.Project.Cards[0].Id), (start.Card!.Front.Name, start.Card.Front.Style, start.ReplaceCardId));
        Assert.Equal("real-show", screen.FindComponent<CardEditor>().Instance.Face.Style);
    }

    [Fact]
    public async Task A_card_made_here_keeps_its_own_words_and_goes_back_to_the_creator()
    {
        var card = CustomCard.Create() with { Front = new CustomFace { Name = "Mizzium Mortars", RulesText = "My words" } };
        _made.Saved[card.Id] = card;
        var screen = Start();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, new ArtRef(ArtKind.Custom, card.Id.ToString(), "Made here", "key"))));
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("mine")));

        var start = screen.WaitForComponent<CreateCardWindow>().Instance.Start!;
        Assert.Equal(("My words", "key1"), (start.Card!.Front.RulesText, start.Card.Front.ArtKey));
        Assert.NotEqual(card.Id, start.Card.Id); // the other copy still uses the saved one
    }

    private sealed class FakeRemaker : ICardRemaker
    {
        public string? Problem { get; set; }

        private ArtRef Made(string key) => Problem is null ? new(ArtKind.Frame, key, "Borderless frame") : throw new OutsideServiceException(Problem);
        public Task<ArtRef> FullArtAsync(string cardName, ArtRef? current, CancellationToken cancel = default) => Task.FromResult(Made("full"));
        public Task<ArtRef> WithPictureAsync(string cardName, ArtRef? current, string picture, CancellationToken cancel = default) => Task.FromResult(Made($"own {picture}"));
        public Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default) => Task.FromResult(new CustomFace { Name = cardName, Style = "real-show" });
    }

    private sealed class Dropped(string text) : IJSStreamReference
    {
        public long Length { get; init; } = text.Length;
        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

using System.Text;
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

public sealed class CardMenuTests : AppTests
{
    public CardMenuTests() => Services.AddSingleton<IArtFinder>(new FakeFinder(ArtKind.Frame, FakeFinder.Option(ArtKind.Frame, "f")));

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
        Assert.Equal("my picture", Images.Images["key1"]);
    }

    [Fact]
    public async Task A_picture_dropped_on_a_card_becomes_its_art_at_once()
    {
        var screen = Start();
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("dropped")));
        screen.WaitForAssertion(() => Assert.Equal(["own key1", null], Keys));
        Assert.Equal("dropped", Images.Images["key1"]);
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

        Images.Reject = ImageRejection.NotAnImage;
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("virus")));
        screen.WaitForAssertion(() => Assert.Contains(new ImageRejectedException(ImageRejection.NotAnImage).Message, screen.Find(".card-menu").TextContent));

        Remaker.Problem = "No real card";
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
    public async Task A_cardMade_here_keeps_its_own_words_and_goes_back_to_the_creator()
    {
        var card = CustomCard.Create() with { Front = new CustomFace { Name = "Mizzium Mortars", RulesText = "My words" } };
        Made.Saved[card.Id] = card;
        var screen = Start();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, new ArtRef(ArtKind.Custom, card.Id.ToString(), "Made here", "key"))));
        await Ask(screen, (c, id) => c.DropPicture(id, 10, 10, new Dropped("mine")));

        var start = screen.WaitForComponent<CreateCardWindow>().Instance.Start!;
        Assert.Equal(("My words", "key1"), (start.Card!.Front.RulesText, start.Card.Front.ArtKey));
        Assert.NotEqual(card.Id, start.Card.Id); // the other copy still uses the saved one
    }

    private sealed class Dropped(string text) : IJSStreamReference
    {
        public long Length { get; init; } = text.Length;
        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

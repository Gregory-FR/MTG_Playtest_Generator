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
using Playtest.UI.Features.Art;
using Playtest.UI.Features.Creator;
using Playtest.UI.Pages;
using Playtest.UI.State;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Art;

public sealed class CardMenuTests : AppTests
{
    private IRenderedComponent<Home> Start(int copies = 2)
    {
        var screen = Render<Home>();
        screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Mizzium Mortars", copies)));
        return screen;
    }

    private Task Ask(IRenderedComponent<Home> screen, Action<ArtChooser, string> ask) =>
        screen.InvokeAsync(() => ask(screen.FindComponent<ArtChooser>().Instance, Workspace.Project.Cards[0].Id.ToString()));

    private Task OpenMenu(IRenderedComponent<Home> screen) => Ask(screen, (c, id) => c.OpenMenu(id, 10, 10));

    private Task Drop(IRenderedComponent<Home> screen, Dropped? picture) => screen.InvokeAsync(() =>
        screen.FindComponent<ArtChooser>().Instance.DropPicture(Workspace.Project.Cards[0].Id.ToString(), "C:\\pictures\\me.png", picture));

    private static CustomFace Face(IRenderedComponent<Home> screen) => screen.FindComponent<CardEditor>().Instance.Face;

    private static string CurrentArt(IRenderedComponent<Home> screen) => screen.Find(".cc-now strong").TextContent;

    [Fact]
    public async Task The_only_choice_opens_the_card_editor()
    {
        var screen = Start();
        await OpenMenu(screen);
        Assert.Equal(["Open in card editor"], screen.FindAll(".card-menu button").Select(b => b.TextContent));
        await screen.InvokeAsync(() => screen.Find(".card-menu button").Click());

        screen.WaitForElement(".cc-picture");
        Assert.Equal(("Mizzium Mortars", "real-show"), (Face(screen).Name, Face(screen).Style));
        Assert.Equal(("Edit card", "Art by X (Scryfall)"), (screen.Find("h2").TextContent, CurrentArt(screen)));
        Assert.Empty(screen.FindAll(".card-menu"));
        Assert.Equal([null, null], Keys);
    }

    [Fact]
    public async Task A_picture_dropped_on_a_card_is_put_on_it_in_the_editor()
    {
        var screen = Start();
        await Drop(screen, new Dropped("dropped"));
        screen.WaitForAssertion(() => Assert.Equal("key1", Face(screen).ArtKey));
        Assert.Equal("dropped", Images.Images["key1"]);
        screen.WaitForAssertion(() => Assert.Equal("me.png", CurrentArt(screen))); // without its folder
        Assert.Equal([null, null], Keys);

        await screen.InvokeAsync(() => screen.Find(".cc-foot form").Submit());
        screen.WaitForAssertion(() => Assert.Equal(ArtKind.Custom, Workspace.Project.Cards[0].Art?.Kind));
        Assert.Null(Workspace.Project.Cards[1].Art);
    }

    public static TheoryData<string> BadPictures => ["none", "large", "refused"];

    [Theory, MemberData(nameof(BadPictures))]
    public async Task A_picture_that_cannot_be_used_is_explained_and_changes_nothing(string kind)
    {
        if (kind == "refused") Images.Reject = ImageRejection.NotAnImage;
        var screen = Start();
        await Drop(screen, kind == "none" ? null : new Dropped("x") { Length = kind == "large" ? ImageLimits.Default.MaxFileBytes + 1 : 1 });
        var why = kind switch
        {
            "none" => "wasn't a picture file",
            "large" => new ImageRejectedException(ImageRejection.FileTooLarge).Message,
            _ => new ImageRejectedException(ImageRejection.NotAnImage).Message,
        };
        screen.WaitForAssertion(() => Assert.Contains(why, screen.Find(".cc-side .warning").TextContent));
        Assert.Equal("art", Face(screen).ArtKey);
        Assert.Equal([null, null], Keys);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_card_made_here_keeps_its_own_words_and_its_copies(bool all)
    {
        var card = CustomCard.Create() with { Front = new CustomFace { Name = "Mizzium Mortars", RulesText = "My words" } };
        Made.Saved[card.Id] = card;
        var screen = Start();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, new ArtRef(ArtKind.Custom, card.Id.ToString(), "Made here", "key"), allCopies: true)));
        await OpenMenu(screen);
        await screen.InvokeAsync(() => screen.Find(".card-menu button").Click());
        screen.WaitForElement(".cc-picture");
        Assert.Equal("My words", Face(screen).RulesText);

        if (all) await screen.InvokeAsync(() => screen.Find(".cc-foot .tick input").Change(true));
        await screen.InvokeAsync(() => screen.Find(".cc-foot form").Submit());
        screen.WaitForAssertion(() => Assert.Empty(screen.FindAll(".cc")));
        // The copy left alone still has the saved card behind it.
        Assert.Equal((all, true), (Keys[0] == card.Id.ToString(), Keys[1] == card.Id.ToString()));
        Assert.Equal(all ? 1 : 2, Made.Saved.Count);
    }

    [Fact]
    public async Task A_card_whose_text_is_not_known_opens_with_just_its_name()
    {
        Remaker.Problem = "No real card";
        var screen = Start();
        await OpenMenu(screen);
        await screen.InvokeAsync(() => screen.Find(".card-menu button").Click());
        screen.WaitForElement(".cc-picture");
        Assert.Contains("No real card", screen.Find(".cc-foot").TextContent);
        Assert.Equal("Mizzium Mortars", Face(screen).Name);
    }

    private sealed class Dropped(string text) : IJSStreamReference
    {
        public long Length { get; init; } = text.Length;
        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

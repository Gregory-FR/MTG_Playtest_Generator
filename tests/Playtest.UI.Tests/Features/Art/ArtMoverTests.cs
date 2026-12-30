using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.UI.Features.Art;
using Playtest.UI.Pages;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Art;

public sealed class ArtMoverTests : AppTests
{
    private readonly FakeFinder _frames = new(ArtKind.Frame, FakeFinder.Option(ArtKind.Frame, "f"), FakeFinder.Option(ArtKind.Frame, "f2"));

    public ArtMoverTests()
    {
        Services.AddSingleton<IArtFinder>(_frames);
        // The art area is 50 mm wide in the fake.
        JSInterop.SetupModule("./_content/Playtest.UI/Features/Creator/ArtHandle.razor.js").Setup<double>("startDrag", _ => true).SetResult(500);
    }

    private async Task<IRenderedComponent<Home>> OpenGallery(int copies)
    {
        var screen = Render<Home>();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Mossy Hollow", copies)));
        await OpenPopup(screen);
        screen.Find(".art-count").Click();
        return screen;
    }

    private static Task OpenPopup(IRenderedComponent<Home> screen) => screen.InvokeAsync(() =>
        screen.FindComponent<ArtChooser>().Instance.OpenPopup(screen.Find("[data-card]").GetAttribute("data-card")!, 10, 10, false));

    private static async Task Drag(IRenderedComponent<Home> screen, double toX, double toY)
    {
        screen.WaitForElement(".cc-art[tabindex]");
        await screen.InvokeAsync(() => screen.Find(".cc-art").PointerDown(new PointerEventArgs { ClientX = 100, ClientY = 100 }));
        await screen.InvokeAsync(() => screen.Find(".cc-art").PointerMove(new PointerEventArgs { ClientX = toX, ClientY = toY }));
        await screen.InvokeAsync(() => screen.Find(".cc-art").PointerUp(new PointerEventArgs()));
    }

    [Fact]
    public async Task Art_is_moved_past_the_frames_edge_and_saved_with_the_frame()
    {
        var screen = await OpenGallery(1);
        screen.FindAll(".art-move")[1].Click();
        Assert.Equal(2, screen.FindAll(".dialog").Count); // the gallery stays behind it

        await Drag(screen, 100, 300); // 20 mm down, where the picture only just fills the height
        screen.WaitForAssertion(() => Assert.False(Button(screen, "Put it back").HasAttribute("disabled")));
        Assert.Null(Keys[0]);
        Button(screen, "Save").Click();

        screen.WaitForAssertion(() => Assert.Equal("f2@1,0.5,0", Keys[0]));
        Assert.Empty(screen.FindAll(".dialog"));
        Assert.NotNull(Workspace.Project.Cards[0].Art!.PreviewKey);
        await screen.InvokeAsync(Workspace.UndoAsync);
        Assert.Null(Keys[0]);
    }

    [Fact]
    public async Task With_copies_the_question_comes_after_and_going_back_loses_nothing()
    {
        var screen = await OpenGallery(2);
        screen.FindAll(".art-move")[0].Click();
        await Drag(screen, 200, 100);
        Button(screen, "Save").Click();
        screen.WaitForAssertion(() => Assert.Contains("all 2 copies?", screen.Markup));

        Button(screen, "Cancel").Click(); // the question
        Assert.Equal(2, screen.FindAll(".dialog").Count);
        Assert.False(Button(screen, "Put it back").HasAttribute("disabled"));
        Button(screen, "Save").Click();
        screen.WaitForAssertion(() => Button(screen, "All 2 copies"));
        Button(screen, "All 2 copies").Click();
        screen.WaitForAssertion(() => Assert.Equal(["f@1,0.38,0.5", "f@1,0.38,0.5"], Keys));
    }

    [Fact]
    public async Task Escape_or_cancel_closes_only_the_front_window()
    {
        var screen = await OpenGallery(1);
        foreach (var close in new Action[] { () => Button(screen, "Cancel").Click(), () => screen.FindAll(".dialog")[^1].KeyDown("Escape"), () => screen.FindAll(".dialog")[0].KeyDown("Escape") })
        {
            screen.FindAll(".art-move")[0].Click();
            close();
            Assert.Single(screen.FindAll(".dialog"));
        }
        Assert.Null(Keys[0]);
    }

    [Fact]
    public async Task The_popup_opens_it_for_the_frame_on_the_card_and_it_can_be_put_back()
    {
        var screen = await OpenGallery(1);
        screen.FindAll(".art-tile")[0].Click();
        Assert.Equal("f", Keys[0]);
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, FakeFinder.Option(ArtKind.Frame, "f@0.5,0.3,0.4").Art)));

        await OpenPopup(screen);
        Button(screen, "Move the art…").Click();
        screen.WaitForElement(".cc-art[tabindex]");
        Assert.Single(screen.FindAll(".dialog"));
        Assert.Equal("50", screen.Find(".dialog input[type=range]").GetAttribute("value"));
        screen.Find(".dialog input[type=range]").Input("30");
        screen.WaitForAssertion(() => Assert.Equal("30", screen.Find(".dialog input[type=range]").GetAttribute("value")));
        Button(screen, "Put it back").Click();
        Button(screen, "Save").Click();
        screen.WaitForAssertion(() => Assert.Equal("f", Keys[0]));
        Assert.Empty(screen.FindAll(".dialog"));
    }

    [Fact]
    public async Task Without_a_frame_there_is_nothing_to_move()
    {
        var screen = Render<Home>();
        await screen.InvokeAsync(() => Workspace.EditAsync(p => p.AddCards("Mossy Hollow", 1)));
        await OpenPopup(screen);
        Assert.True(Button(screen, "Move the art…").HasAttribute("disabled"));
    }
}

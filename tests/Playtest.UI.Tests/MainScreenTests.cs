using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.Components;

namespace Playtest.UI.Tests;

public sealed class MainScreenTests : BunitContext
{
    private readonly FakeProjects _projects = new();
    private readonly FakeSettings _settings = new();
    private readonly FakeRenderer _renderer = new();

    public MainScreenTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./_content/Playtest.UI/shortcuts.js").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IProjectStore>(_projects);
        Services.AddSingleton<ISettingsStore>(_settings);
        Services.AddSingleton<ICardRenderer>(_renderer);
        Services.AddSingleton<ICardDatabase>(new FakeCards());
        Services.AddPlaytestUi();
    }

    private Workspace Workspace => Services.GetRequiredService<Workspace>();

    private static IElement Button(IRenderedComponent<MainScreen> screen, string text) =>
        screen.FindAll("button").Last(b => b.TextContent.Trim() == text);

    private static void Add(IRenderedComponent<MainScreen> screen, string name, int copies)
    {
        Button(screen, "Add cards").Click();
        var inputs = screen.FindAll(".dialog input");
        inputs[0].Input(name);
        screen.FindAll(".dialog input")[1].Input(copies.ToString(CultureInfo.InvariantCulture));
        screen.Find(".dialog form").Submit();
        Button(screen, "Done").Click();
    }

    [Fact]
    public void Adding_cards_fills_sheets_of_nine()
    {
        var screen = Render<MainScreen>();
        Assert.Single(screen.FindAll(".sheet"));

        Add(screen, "Stomping Ground", 10);

        Assert.Equal(2, screen.FindAll(".sheet").Count);
        Assert.Equal(10, screen.FindAll(".card").Count);
        Assert.Equal(8, screen.FindAll(".empty").Count);
        Assert.Contains("10 cards, unsaved changes", screen.Find(".title").TextContent);
    }

    [Fact]
    public void Art_fills_the_whole_bleed_area_and_is_drawn_once_for_all_copies()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 4);
        _renderer.Drawn.Clear();
        var art = new ArtRef(ArtKind.Upload, "k", "Mine", new string('a', 64));

        screen.InvokeAsync(() => Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, art, allCopies: true)));

        screen.WaitForAssertion(() => Assert.Equal(4, screen.FindAll("svg image").Count));
        Assert.Equal("66", screen.Find("svg image").GetAttribute("width"));
        Assert.Equal("91", screen.Find("svg image").GetAttribute("height"));
        Assert.Single(_renderer.Drawn);
    }

    [Fact]
    public void Missing_names_are_explained_without_blocking_the_button()
    {
        var screen = Render<MainScreen>();
        Button(screen, "Add cards").Click();
        Assert.False(Button(screen, "Add").HasAttribute("disabled")); // or a quick Enter would be ignored
        screen.Find(".dialog form").Submit();
        Assert.Contains("Enter a card name", screen.Find("[role=status]").TextContent);
        Assert.Empty(screen.FindAll(".card"));
        Button(screen, "Done").Click();

        Button(screen, "Save").Click();
        screen.Find(".dialog input").Input(" ");
        screen.Find(".dialog form").Submit();
        Assert.Contains("Enter a name first", screen.Find("[role=status]").TextContent);
        Assert.Empty(_projects.Saved);
    }

    [Fact]
    public void Removing_a_card_can_be_undone()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 2);

        screen.Find(".remove").Click();
        Assert.Single(screen.FindAll(".card"));

        Button(screen, "Undo").Click();
        Assert.Equal(2, screen.FindAll(".card").Count);
    }

    [Fact]
    public void The_first_save_asks_for_a_name_and_the_next_does_not()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 1);

        Button(screen, "Save").Click();
        screen.Find(".dialog input").Input("My deck");
        screen.Find(".dialog form").Submit();
        Assert.Contains("1 card, saved", screen.Find(".title").TextContent);

        Add(screen, "Island", 1);
        Button(screen, "Save").Click();

        Assert.Empty(screen.FindAll(".dialog"));
        Assert.Equal(("My deck", 2), (_projects.Saved.Values.Single().Name, _projects.Saved.Values.Single().Cards.Count));
    }

    [Fact]
    public void Starting_a_new_project_offers_to_save_first_and_then_carries_on()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 1);
        Button(screen, "File").Click();
        Button(screen, "New").Click();
        Assert.Contains("Save your changes?", screen.Find(".dialog").TextContent);

        Button(screen, "Save").Click(); // never saved before, so it asks for a name
        screen.Find(".dialog input").Input("Kept");
        screen.Find(".dialog form").Submit();

        Assert.Equal("Kept", _projects.Saved.Values.Single().Name);
        Assert.Empty(screen.FindAll(".card"));
        Assert.Empty(screen.FindAll(".dialog"));
    }

    [Fact]
    public void Cancelling_keeps_the_open_project()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 1);
        Button(screen, "File").Click();
        Button(screen, "New").Click();
        Button(screen, "Cancel").Click();

        Assert.Single(screen.FindAll(".card"));
    }

    [Fact]
    public void A_saved_project_can_be_opened_and_deleting_asks_first()
    {
        var deck = Project.Create("Old deck").AddCards("Forest", 4);
        _projects.Saved[deck.Id] = deck;
        var screen = Render<MainScreen>();
        Button(screen, "File").Click();
        Button(screen, "Open…").Click();

        Button(screen, "Delete").Click();
        Assert.Contains("can't be undone", screen.Find(".dialog").TextContent);
        Button(screen, "Keep").Click();
        Assert.Single(_projects.Saved);

        screen.Find(".open").Click();
        Assert.Equal(4, screen.FindAll(".card").Count);
        Assert.Contains("Old deck", screen.Find(".title").TextContent);
    }

    [Fact]
    public void Bleed_that_does_not_fit_the_paper_cannot_be_chosen()
    {
        var screen = Render<MainScreen>();
        Button(screen, "Print setup").Click();

        screen.Find(".dialog input[type=number]").Input("3");
        Assert.Contains("don't fit on US Letter", screen.Find("[role=status]").TextContent);
        Assert.True(Button(screen, "Use these settings").HasAttribute("disabled"));

        screen.Find(".dialog select").Change("A4");
        screen.Find(".dialog form").Submit();

        Assert.Equal((PaperSize.A4, 3), (Workspace.Project.Paper, Workspace.Project.Cutter.BleedMm));
        Assert.Equal("0 0 210 297", screen.Find("svg").GetAttribute("viewBox"));
    }

    [Fact]
    public void Card_names_are_shown_as_text_and_never_run()
    {
        var screen = Render<MainScreen>();
        Add(screen, "<script>x</script>", 1);

        Assert.Empty(screen.FindAll("script"));
        Assert.Contains("<script>x</script>", screen.Find(".name").TextContent);
    }

    [Fact]
    public void The_sheet_is_drawn_correctly_on_a_pc_that_uses_decimal_commas()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var screen = Render<MainScreen>();
            Assert.Equal("0 0 215.9 279.4", screen.Find("svg").GetAttribute("viewBox"));
            Assert.DoesNotContain(",", screen.Find("svg").InnerHtml);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Unsaved_work_from_last_time_is_offered_back()
    {
        _projects.Recovery = Project.Create("Lost").AddCards("Forest", 2);
        var screen = Render<MainScreen>();
        Assert.Contains("Lost", screen.Find(".banner").TextContent);

        Button(screen, "Restore").Click();

        Assert.Equal(2, screen.FindAll(".card").Count);
        Assert.Empty(screen.FindAll(".banner"));
    }

    [Fact]
    public async Task Shortcuts_save_and_undo_but_not_behind_a_window()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 1);

        await screen.InvokeAsync(() => screen.Instance.OnShortcut("save"));
        Assert.Contains("Save project", screen.Find(".dialog").TextContent);
        await screen.InvokeAsync(() => screen.Instance.OnShortcut("undo"));
        Assert.Single(screen.FindAll(".card"));

        Button(screen, "Cancel").Click();
        await screen.InvokeAsync(() => screen.Instance.OnShortcut("undo"));
        Assert.Empty(screen.FindAll(".card"));
    }
}

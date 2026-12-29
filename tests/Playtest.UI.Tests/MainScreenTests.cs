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
        Services.AddSingleton<IImageLibrary>(new FakeImages());
        Services.AddSingleton<ICardDatabase>(new FakeCardDatabase());
        Services.AddScreenFakes();
        Services.AddPlaytestUi();
    }

    private Workspace Workspace => Services.GetRequiredService<Workspace>();

    private static IElement Button(IRenderedComponent<MainScreen> screen, string text) =>
        screen.FindAll("button").Last(b => b.TextContent.Trim() == text);

    private static void Open(IRenderedComponent<MainScreen> screen, string menu, string item)
    {
        screen.Find($"button[aria-label={menu}]").Click();
        Button(screen, item).Click();
        Assert.Empty(screen.FindAll(".menu-items"));
    }

    private static void Add(IRenderedComponent<MainScreen> screen, string name, int copies)
    {
        screen.Find("#add-card").Input($"{copies} {name}");
        screen.Find(".add-panel form").Submit();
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
        Assert.Contains("10 cards", screen.Find(".title").TextContent);
        Assert.Equal(2, screen.FindAll(".sheet.unsaved").Count);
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
        screen.Find(".add-panel form").Submit();
        Assert.Contains("Enter a card name", screen.Find("[role=status]").TextContent);
        Assert.Empty(screen.FindAll(".card"));

        Open(screen, "Project", "Save as…");
        screen.Find(".dialog input").Input(" ");
        screen.Find(".dialog form").Submit();
        Assert.Contains("Enter a name first", screen.Find(".dialog [role=status]").TextContent);
        Assert.Empty(_projects.Saved);
    }

    [Fact]
    public void Removing_a_card_can_be_undone()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 2);

        screen.Find(".remove").Click();
        Assert.Single(screen.FindAll(".card"));

        screen.InvokeAsync(() => screen.Instance.OnShortcut("undo"));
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
        Assert.Equal("Saved", screen.Find(".save-state [role=status]").TextContent);
        Assert.Single(screen.FindAll(".sheet.saved"));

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
        Open(screen, "Project", "New");
        Assert.Contains("Save your changes?", screen.Find(".dialog").TextContent);

        Button(screen, "Save").Click(); // never saved before, so it asks for a name
        screen.Find(".dialog input").Input("Kept");
        screen.Find(".dialog form").Submit();

        Assert.Equal("Kept", _projects.Saved.Values.Single().Name);
        Assert.Empty(screen.FindAll(".card"));
        Assert.Empty(screen.FindAll(".dialog"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saving_before_a_new_project_never_loses_what_was_done_meanwhile(bool asksAgain)
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 1);
        Open(screen, "Project", "New");
        Button(screen, "Save").Click();
        screen.Find(".dialog input").Input("Kept");
        var slow = _projects.Hold = new TaskCompletionSource();
        screen.Find(".dialog form").Submit();

        await screen.InvokeAsync(() => { _ = Workspace.EditAsync(p => p.AddCards("Island")); });
        if (asksAgain) Open(screen, "Project", "New");
        await screen.InvokeAsync(slow.SetResult);

        screen.WaitForAssertion(() => Assert.Contains("Save your changes?", screen.Find(".dialog").TextContent));
        Assert.Equal("Island", Workspace.Project.Cards[^1].Name);
    }

    [Fact]
    public void Cancelling_keeps_the_open_project()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 1);
        Open(screen, "Project", "New");
        Button(screen, "Cancel").Click();

        Assert.Single(screen.FindAll(".card"));
    }

    [Fact]
    public void A_saved_project_can_be_opened_and_deleting_asks_first()
    {
        var deck = Project.Create("Old deck").AddCards("Forest", 4);
        _projects.Saved[deck.Id] = deck;
        var screen = Render<MainScreen>();
        Open(screen, "Project", "Open…");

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
        Open(screen, "Settings", "Paper and cutter");

        screen.Find(".dialog input[type=number]").Input("3");
        Assert.Contains("don't fit on US Letter", screen.Find(".dialog [role=status]").TextContent);
        Assert.True(Button(screen, "Use these settings").HasAttribute("disabled"));

        screen.Find(".dialog select").Change("A4");
        screen.Find(".dialog form").Submit();

        Assert.Equal((PaperSize.A4, 3), (Workspace.Project.Paper, Workspace.Project.Cutter.BleedMm));
        Assert.Equal("0 0 210 297", screen.Find(".sheet svg").GetAttribute("viewBox"));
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
            Assert.Equal("0 0 215.9 279.4", screen.Find(".sheet svg").GetAttribute("viewBox"));
            Assert.DoesNotContain(",", screen.Find(".sheet svg").InnerHtml);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Unsaved_work_from_last_time_is_simply_there_with_a_yellow_edge()
    {
        _projects.Recovery = Project.Create("Lost").AddCards("Forest", 2);
        var screen = Render<MainScreen>();

        Assert.Contains("Lost", screen.Find(".title").TextContent);
        Assert.Equal(2, screen.FindAll(".card").Count);
        Assert.Single(screen.FindAll(".sheet.unsaved"));
        Assert.Empty(screen.FindAll(".banner"));
    }

    [Fact]
    public void An_untouched_new_project_is_neither_saved_nor_unsaved()
    {
        var screen = Render<MainScreen>();
        Assert.Empty(screen.FindAll(".sheet.saved, .sheet.unsaved, .save-state"));
    }

    [Fact]
    public void Backs_are_hidden_until_asked_for_and_a_click_on_one_changes_it()
    {
        var screen = Render<MainScreen>();
        Add(screen, "Forest", 2);
        Assert.Empty(screen.FindAll(".back-side"));

        Button(screen, "Show backs").Click();
        Assert.Equal(2, screen.FindAll(".back-side").Count);
        Assert.Empty(screen.FindAll("[data-card], .remove")); // art is chosen on the fronts
        screen.Find(".back-side").Click();
        Assert.Contains("ard back", screen.Find(".dialog h2").TextContent);
        screen.Find(".dialog button.icon").Click();

        Button(screen, "Show fronts").Click();
        Assert.Equal(2, screen.FindAll("[data-card]").Count);
    }

    [Fact]
    public void Dark_mode_is_a_switch_in_the_settings_and_is_remembered()
    {
        var screen = Render<MainScreen>();
        Assert.Empty(screen.FindAll(".app.dark"));

        screen.Find("button[aria-label=Settings]").Click();
        Button(screen, "Dark mode").Click();
        Assert.Single(screen.FindAll(".app.dark"));
        Assert.True(_settings.Settings.IsDark);
        Assert.Equal("true", screen.Find("[role=menuitemcheckbox]").GetAttribute("aria-checked")); // still open, to switch it back

        Button(screen, "Dark mode").Click();
        Assert.Empty(screen.FindAll(".app.dark"));
    }

    [Theory]
    [InlineData("open", "Open a project")]
    [InlineData("help", "Keyboard shortcuts")]
    public async Task Shortcuts_open_windows(string action, string title)
    {
        var screen = Render<MainScreen>();
        await screen.InvokeAsync(() => screen.Instance.OnShortcut(action));
        Assert.Equal(title, screen.Find(".dialog h2").TextContent);
    }

    [Theory]
    [InlineData("imported", "4 Forest\n1 Opt", "Press Enter to add 5 cards")]
    [InlineData("imported", "4", "No cards were found")]
    [InlineData("import-empty", "", "Copy a list first")]
    [InlineData("import-refused", "", "Press Ctrl+V")]
    [InlineData("import-too-long", "", "far too long")]
    public async Task Pasting_a_list_by_shortcut_says_how_it_went_and_adds_nothing_yet(string result, string list, string expected)
    {
        var screen = Render<MainScreen>();
        screen.Find("#add-list").Input(list);
        await screen.InvokeAsync(() => screen.Instance.OnShortcut(result));

        Assert.Contains(expected, screen.FindAll(".add-panel [role=status]")[^1].TextContent);
        Assert.Empty(screen.FindAll(".card"));
    }

    [Fact]
    public void Escape_closes_a_menu()
    {
        var screen = Render<MainScreen>();
        screen.Find("button[aria-label=Settings]").Click();
        screen.Find(".menu-items").KeyDown("Escape");
        Assert.Empty(screen.FindAll(".menu-items"));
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

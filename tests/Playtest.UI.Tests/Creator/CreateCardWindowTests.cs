using System.Text;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.Features;
using Playtest.UI.Features.Creator;

namespace Playtest.UI.Tests.Creator;

public sealed class CreateCardWindowTests : BunitContext
{
    private readonly FakeCreatorRenderer _renderer = new();
    private readonly FakeMadeCards _cards = new();
    private readonly FakeImages _images = new();
    private readonly FakeCardDatabase _database = new();
    private readonly FakeSymbols _symbols = new();
    private int _closed;

    public CreateCardWindowTests()
    {
        DefaultWaitTimeout = TimeSpan.FromSeconds(10); // a busy PC can be slow
        JSInterop.Mode = JSRuntimeMode.Loose;
        var script = JSInterop.SetupModule("./_content/Playtest.UI/creator.js");
        script.Mode = JSRuntimeMode.Loose;
        script.Setup<double>("startDrag", _ => true).SetResult(630); // 10 pixels to a millimetre
        Services.AddSingleton<IProjectStore>(new FakeProjects());
        Services.AddSingleton<ISettingsStore>(new FakeSettings());
        Services.AddSingleton<ICardRenderer>(new FakeRenderer());
        Services.AddSingleton<ICustomCardRenderer>(_renderer);
        Services.AddSingleton<ICustomCardStore>(_cards);
        Services.AddSingleton<IImageLibrary>(_images);
        Services.AddPlaytestUi();
    }

    private Workspace Workspace => Services.GetRequiredService<Workspace>();

    private IRenderedComponent<CreateCardWindow> Open(CreateCardStart? start = null)
    {
        var window = Render<CreateCardWindow>(p => p.Add(w => w.Workspace, Workspace).Add(w => w.Start, start).Add(w => w.OnClose, () => _closed++));
        window.WaitForElement(".cc-picture");
        return window;
    }

    /// <summary>Lets clicks and typing sent so far finish. On a busy PC they can still be waiting their turn.</summary>
    private static IRenderedComponent<CreateCardWindow> Settled(IRenderedComponent<CreateCardWindow> window)
    {
        window.InvokeAsync(() => { }).Wait(TimeSpan.FromSeconds(10));
        return window;
    }

    /// <summary>Finds something, waiting for it if need be, and uses it before the screen can be redrawn in between.</summary>
    private static void Do(IRenderedComponent<CreateCardWindow> window, Func<IElement> find, Action<IElement> use)
    {
        for (var tries = 0; ; tries++)
        {
            var isDone = window.InvokeAsync(() =>
            {
                IElement found;
                try { found = find(); }
                catch (Exception e) when (tries < 500 && (e is ElementNotFoundException or InvalidOperationException or ArgumentOutOfRangeException)) { return false; }
                use(found);
                return true;
            }).GetAwaiter().GetResult();
            if (isDone) return;
            Thread.Sleep(20);
        }
    }

    private static IElement Button(IRenderedComponent<CreateCardWindow> window, string text) =>
        Settled(window).FindAll("button").Last(b => b.TextContent.Trim() == text);

    private static IElement Part(IRenderedComponent<CreateCardWindow> window, string label) =>
        window.WaitForElement($".cc-part[aria-label^='{label}']");

    private static IElement PartNow(IRenderedComponent<CreateCardWindow> window, string label) => window.Find($".cc-part[aria-label^='{label}']");

    private static void Type(IRenderedComponent<CreateCardWindow> window, string label, string text)
    {
        Do(window, () => PartNow(window, label), e => e.Click());
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input(text));
        Do(window, () => Settled(window).Find(".cc-edit"), e => e.KeyDown("Enter"));
    }

    private static string Shown(IRenderedComponent<CreateCardWindow> window) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(Settled(window).Find(".cc-picture").GetAttribute("src")!.Split(',')[1])).Split('@')[0];

    private static void ShowsPicture(IRenderedComponent<CreateCardWindow> window, string title) =>
        window.WaitForAssertion(() => Assert.Equal(title, Shown(window)));

    private static string Question(IRenderedComponent<CreateCardWindow> window) => Settled(window).Find("[role=alertdialog]").TextContent;

    [Fact]
    public void A_card_typed_on_the_card_goes_on_the_sheet_at_print_quality()
    {
        var window = Open();
        Type(window, "Card name", "Granny Smith");
        Type(window, "Mana cost", "2G");
        Type(window, "Type line", "Creature — Human");
        Type(window, "Power and toughness", "3/4");
        Type(window, "Artist", "Me");
        Do(window, () => PartNow(window, "Rules"), e => e.Click());
        Do(window, () => Settled(window).FindAll(".cc-edit textarea")[0], e => e.Input("Reach"));
        Do(window, () => Settled(window).FindAll(".cc-edit textarea")[1], e => e.Input("Yum."));
        Do(window, () => Settled(window).Find(".cc-foot input"), e => e.Input("2"));
        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());
        window.WaitForAssertion(() => Assert.Equal(1, _closed));

        Assert.Equal(["Granny Smith", "Granny Smith"], Workspace.Project.Cards.Select(c => c.Name));
        var art = Workspace.Project.Cards[0].Art!;
        Assert.Equal((ArtKind.Custom, "Granny Smith@800"), (art.Kind, _images.Images[art.LibraryKey!]));
        var saved = Assert.Single(_cards.Saved.Values);
        Assert.Equal(art.Key, saved.Id.ToString());
        Assert.Equal(new CustomFace
        {
            Name = "Granny Smith", ManaCost = "2G", TypeLine = "Creature — Human", RulesText = "Reach", FlavorText = "Yum.", Power = "3", Toughness = "4", Artist = "Me",
            Style = "real-modern", // new cards start on a real frame
        }, saved.Front);

        Assert.True(Workspace.CanUndo);
    }

    [Fact]
    public void Escape_puts_a_part_back_as_it_was_without_closing_the_window()
    {
        var window = Open();
        Type(window, "Card name", "First");
        Do(window, () => PartNow(window, "Card name"), e => e.Click());
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Second"));
        Do(window, () => Settled(window).Find(".cc-edit"), e => e.KeyDown("Escape"));

        Assert.Contains("First", Part(window, "Card name").GetAttribute("aria-label"));
        Assert.Empty(Settled(window).FindAll("[role=alertdialog]"));
        ShowsPicture(window, "First");
    }

    [Fact]
    public void An_old_preview_never_replaces_a_newer_one()
    {
        var window = Open();
        var slow = _renderer.Hold = new TaskCompletionSource();
        Do(window, () => PartNow(window, "Card name"), e => e.Click());
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Old"));
        Assert.True(SpinWait.SpinUntil(() => _renderer.Has("Old"), TimeSpan.FromSeconds(10)));
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Newer"));
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Newest"));

        _renderer.Hold = null;
        slow.SetResult();

        ShowsPicture(window, "Newest");
        Assert.False(_renderer.Has("Newer")); // typing in between is skipped
    }

    [Fact]
    public void Nothing_is_added_without_a_name_and_the_button_explains_why()
    {
        var window = Open();
        Assert.False(Button(window, "Add to sheet").HasAttribute("disabled"));
        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());

        window.WaitForAssertion(() => Assert.NotNull(Settled(window).Find(".cc-edit input[aria-label='Card name']")));
        Assert.Contains("name first", Settled(window).Find(".cc-foot [role=status]").TextContent);
        Assert.Empty(Workspace.Project.Cards);
    }

    [Fact]
    public void Closing_asks_only_when_something_would_be_lost()
    {
        var window = Open();
        Do(window, () => Settled(window).Find(".dialog"), e => e.KeyDown("Escape"));
        Assert.Equal(1, _closed);

        Type(window, "Card name", "Granny");
        Do(window, () => Settled(window).Find("[aria-label=Close]"), e => e.Click());
        Assert.Contains("without saving", Question(window));
        Do(window, () => Settled(window).Find(".dialog"), e => e.KeyDown("Escape")); // answers the question with "no"
        Assert.Empty(Settled(window).FindAll("[role=alertdialog]"));
        Assert.Equal(1, _closed);

        Do(window, () => Settled(window).Find("[aria-label=Close]"), e => e.Click());
        Do(window, () => Button(window, "Save to library"), e => e.Click());
        Assert.Equal(2, _closed);
        Assert.Equal("Granny", Assert.Single(_cards.Saved.Values).Front.Name);
    }

    [Fact]
    public void A_nickname_becomes_the_title_and_the_real_name_stays()
    {
        var window = Open();
        Type(window, "Card name", "Forest");
        Do(window, () => Settled(window).Find(".cc-side .tick input"), e => e.Change(true));
        Do(window, () => window.Find(".cc-edit input[aria-label=Nickname]"), e => e.Input("Home"));
        Do(window, () => Settled(window).Find(".cc-edit"), e => e.KeyDown("Enter"));
        ShowsPicture(window, "Home");
        Assert.Contains("Forest", Part(window, "Real card name").GetAttribute("aria-label"));

        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());
        window.WaitForAssertion(() => Assert.Equal(1, _closed));
        Assert.Equal(("Forest", "Home"), (Workspace.Project.Cards[0].Name, Workspace.Project.Cards[0].Nickname));
    }

    [Fact]
    public void Uploaded_art_goes_through_the_checks_and_refusals_are_explained()
    {
        var window = Open();
        _images.Reject = ImageRejection.NotAnImage;
        Settled(window).FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromText("bad", "bad.png"));
        window.WaitForAssertion(() => Assert.Contains("isn't a PNG", Settled(window).Find(".cc-side .warning").TextContent));
        Assert.Empty(Settled(window).FindAll(".cc-art[tabindex]"));

        _images.Reject = null;
        Settled(window).FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromText("good", "good.png"));
        window.WaitForElement(".cc-art[tabindex]");
        Assert.Equal("good", Assert.Single(_images.Images.Values));
        window.WaitForAssertion(() => Assert.Contains("Looks good to print", Settled(window).Markup));
    }

    [Fact]
    public void Art_can_be_dragged_zoomed_and_moved_with_the_keyboard()
    {
        var window = Open(new CreateCardStart { CardName = "Forest", Art = new ArtRef(ArtKind.Drive, "d", "Art", "full") });
        CustomFace Now() => Settled(window).FindComponent<CardEditor>().Instance.Face;
        window.WaitForElement(".cc-art[tabindex]");

        Do(window, () => window.Find(".cc-art[tabindex]"), e => e.PointerDown(new PointerEventArgs { ClientX = 100, ClientY = 100 }));
        Do(window, () => Settled(window).Find(".cc-art"), e => e.PointerMove(new PointerEventArgs { ClientX = 200, ClientY = 100 })); // 10 mm to the right
        Do(window, () => Settled(window).Find(".cc-art"), e => e.PointerUp(new PointerEventArgs()));
        Assert.Equal(.5 - 10.0 / 80, Now().Crop.X, 6); // the picture is 80 mm wide

        Do(window, () => Settled(window).Find(".cc-art"), e => e.Wheel(new WheelEventArgs { DeltaY = -100 }));
        Assert.Equal(1.08, Now().Crop.Zoom, 6);
        Do(window, () => Settled(window).Find(".cc-art"), e => e.KeyDown("-"));
        Assert.Equal(1, Now().Crop.Zoom, 6);
        var before = Now().Crop.X;
        Do(window, () => Settled(window).Find(".cc-art"), e => e.KeyDown("ArrowLeft"));
        Assert.True(Now().Crop.X > before);

        Do(window, () => Settled(window).Find(".cc-zoom input"), e => e.Input("250"));
        Assert.Equal(2.5, Now().Crop.Zoom);
        Do(window, () => Button(window, "Fit for me"), e => e.Click());
        Assert.Equal(ArtCrop.Automatic, Now().Crop);
    }

    [Fact]
    public void Art_chosen_before_its_preview_arrived_is_fetched_by_the_window()
    {
        var finder = new FakeFinder(ArtKind.Drive);
        Services.AddSingleton<IArtFinder>(finder);
        var window = Open(new CreateCardStart { CardName = "Forest", Art = new ArtRef(ArtKind.Drive, "d", "Art") });

        window.WaitForAssertion(() => Assert.Contains("Only a small preview", Settled(window).Markup));
        Assert.Equal(["d"], finder.Previews);
        Assert.Empty(finder.Pulls); // full size only when asked for
    }

    [Fact]
    public void Without_a_card_database_the_real_card_box_is_explained()
    {
        Assert.Contains("isn't available in this version", Open().Markup);
    }

    [Fact]
    public void A_real_cards_text_can_be_filled_in_and_never_silently_replaces_typing()
    {
        Services.AddSingleton<ICardDatabase>(_database);
        _database.Unknown.Add("Lanowar Elfs");
        _database.Card = _ => new CardInfo("Llanowar Elves", [new CardFace("Llanowar Elves", "{G}", "Creature — Elf Druid", "{T}: Add {G}.") { Power = "1", Toughness = "1" }]);
        var window = Open();
        void LookUp(string name)
        {
            Do(window, () => Settled(window).Find(".cc-side form input"), e => e.Input(name));
            Do(window, () => Settled(window).Find(".cc-side form"), e => e.Submit());
        }

        LookUp("Lanowar Elfs");
        Assert.Contains("No real card called Lanowar Elfs", Settled(window).Find(".cc-side form [role=status]").TextContent);
        LookUp("llanowar elves");
        ShowsPicture(window, "Llanowar Elves");
        Assert.Contains("1/1", Part(window, "Power").GetAttribute("aria-label"));

        Type(window, "Type line", "My own type");
        LookUp("llanowar elves");
        Assert.Contains("Replace the text", Question(window));
        Do(window, () => Button(window, "Keep mine"), e => e.Click());
        Assert.Contains("My own type", Part(window, "Type line").GetAttribute("aria-label"));

        _database.IsOffline = true;
        LookUp("llanowar elves");
        Do(window, () => Button(window, "Replace"), e => e.Click());
        Assert.Contains("can't be reached", Settled(window).Find(".cc-side form [role=status]").TextContent);
        Assert.Contains("My own type", Part(window, "Type line").GetAttribute("aria-label"));
    }

    private void AddTerra()
    {
        Services.AddSingleton<ICardDatabase>(_database);
        Services.AddSingleton<ISetSymbols>(_symbols);
        _database.Card = _ => new CardInfo("Terra", [new CardFace("Terra", "{R}", "Creature", "Trance")]) { SetSymbol = "pfic-m" };
    }

    private static CustomFace FaceIn(IRenderedComponent<CreateCardWindow> window) => Settled(window).FindComponent<CardEditor>().Instance.Face;

    private static void FillInTerra(IRenderedComponent<CreateCardWindow> window)
    {
        Do(window, () => Settled(window).Find(".cc-side form input"), e => e.Input("Terra"));
        Do(window, () => Settled(window).Find(".cc-side form"), e => e.Submit());
    }

    [Fact]
    public void A_real_card_brings_its_own_set_symbol_until_another_is_chosen()
    {
        AddTerra();
        var window = Open();
        FillInTerra(window);
        window.WaitForAssertion(() => Assert.Equal("fic-m", FaceIn(window).SetSymbol));
        Assert.Contains("Final Fantasy Commander (the card's own)", Settled(window).Find(".cc-symbol-now").TextContent);

        Do(window, () => Button(window, "Change"), e => e.Click());
        Do(window, () => Settled(window).Find("[aria-label='Find a set']"), e => e.Input("kaldheim"));
        Do(window, () => Settled(window).FindAll(".cc-sets button").Single(), e => e.Click());
        Assert.Equal("khm-m", FaceIn(window).SetSymbol);
        Do(window, () => Button(window, "Rare"), e => e.Click());
        Assert.Equal("khm-r", FaceIn(window).SetSymbol);
        Do(window, () => Button(window, "None"), e => e.Click());
        Assert.Equal("", FaceIn(window).SetSymbol);
        Do(window, () => Button(window, "Use the card's own"), e => e.Click());
        Assert.Equal("fic-m", FaceIn(window).SetSymbol);
    }

    [Fact]
    public void Art_from_a_printing_decides_which_set_symbol_the_card_gets()
    {
        AddTerra();
        _symbols.OfArt = "fin-r";
        var window = Open(new CreateCardStart { CardName = "Terra", RealCardName = "Terra", Art = new ArtRef(ArtKind.Scryfall, "key", "Final Fantasy", PreviewKey: "small") });
        window.WaitForAssertion(() => Assert.Equal("fin-r", FaceIn(window).SetSymbol));
        Assert.Contains("(the card's own)", Settled(window).Find(".cc-symbol-now").TextContent);
    }

    [Fact]
    public void Both_faces_share_a_symbol_and_a_plain_frame_that_was_chosen_stays()
    {
        AddTerra();
        var window = Open();
        Do(window, () => Settled(window).FindAll(".cc-more summary")[1], e => e.Click());
        Do(window, () => Settled(window).FindAll(".cc-style input")[2], e => e.Change("on"));
        Assert.Contains("Plain frames don't show a set symbol", Settled(window).Markup);
        FillInTerra(window);
        window.WaitForAssertion(() => Assert.Equal(("standard", "fic-m"), (FaceIn(window).Style, FaceIn(window).SetSymbol)));

        Do(window, () => Button(window, "Add a second face"), e => e.Click());
        Assert.Equal("fic-m", FaceIn(window).SetSymbol);
        Do(window, () => Button(window, "Common"), e => e.Click());
        Do(window, () => Button(window, "Flip"), e => e.Click());
        Assert.Equal("fic-c", FaceIn(window).SetSymbol);
    }

    [Fact]
    public void Opening_with_a_card_to_replace_puts_the_result_in_its_place()
    {
        Workspace.EditAsync(p => p.AddCards("Forest", 3));
        var target = Workspace.Project.Cards[1].Id;
        var window = Open(new CreateCardStart { CardName = "Forest", ReplaceCardId = target, Art = new ArtRef(ArtKind.Drive, "d", "Art", PreviewKey: "small") });
        window.WaitForAssertion(() => Assert.Contains("Only a small preview", Settled(window).Find(".cc-warnings").TextContent));

        Do(window, () => Button(window, "Use this card").ParentElement!, e => e.Submit());
        window.WaitForAssertion(() => Assert.Equal(1, _closed));

        Assert.Equal([null, ArtKind.Custom, null], Workspace.Project.Cards.Select(c => c.Art?.Kind));
        Assert.Equal(target, Workspace.Project.Cards[1].Id);
    }

    [Fact]
    public void A_second_face_is_explained_and_can_be_added_as_its_own_card()
    {
        var window = Open();
        Type(window, "Card name", "Day");
        Do(window, () => Button(window, "Add a second face"), e => e.Click());
        Type(window, "Card name", "Night");
        ShowsPicture(window, "Night");
        Do(window, () => Button(window, "Flip"), e => e.Click());
        ShowsPicture(window, "Day");

        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());
        Assert.Contains("one shared back", Question(window));
        Assert.Empty(Workspace.Project.Cards);
        Do(window, () => Button(window, "Add both"), e => e.Click());
        window.WaitForAssertion(() => Assert.Equal(1, _closed));

        Assert.Equal(["Day", "Night"], Workspace.Project.Cards.Select(c => c.Name));
        Workspace.UndoAsync();
        Assert.Empty(Workspace.Project.Cards); // both go in one step
    }

    [Fact]
    public void Saved_cards_can_be_opened_copied_and_deleted_after_asking()
    {
        var old = CustomCard.Create() with { Front = new CustomFace { Name = "Old card" } };
        _cards.Saved[old.Id] = old;
        var window = Open();
        Do(window, () => Button(window, "Open from library"), e => e.Click());
        Do(window, () => window.Find("[aria-label='Start a copy of Old card']"), e => e.Click());
        ShowsPicture(window, "Old card");
        Do(window, () => Button(window, "Save to library"), e => e.Click());
        Assert.Equal(2, _cards.Saved.Count); // the copy is separate

        Do(window, () => Button(window, "Open from library"), e => e.Click());
        Do(window, () => window.Find("[aria-label='Delete Old card']"), e => e.Click());
        Assert.Contains("keep their finished picture", Settled(window).Find(".cc-saved").TextContent);
        Do(window, () => Button(window, "Keep"), e => e.Click());
        Assert.Equal(2, _cards.Saved.Count);
        Do(window, () => Settled(window).Find("[aria-label='Delete Old card']"), e => e.Click());
        Do(window, () => Settled(window).Find(".cc-saved .danger"), e => e.Click());
        Assert.Single(_cards.Saved);
    }

    [Fact]
    public void A_full_disk_keeps_the_window_open_and_says_what_happened()
    {
        _cards.DiskIsFull = true;
        var window = Open();
        Type(window, "Card name", "Granny");
        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());

        window.WaitForAssertion(() => Assert.Contains("on the sheet, but", Settled(window).Find(".cc-foot [role=status]").TextContent));
        Assert.Equal(0, _closed);
        Assert.Single(Workspace.Project.Cards);
    }

    public static TheoryData<Exception> FrameProblems => [new OutsideServiceException("The frames can't be reached."), new ImageRejectedException(ImageRejection.Damaged)];

    [Theory, MemberData(nameof(FrameProblems))]
    public void A_frame_that_cannot_be_had_when_finishing_is_explained(Exception problem)
    {
        var window = Open();
        Type(window, "Card name", "Granny");
        _renderer.Fails = (_, dpi) => dpi == ICustomCardRenderer.PrintDpi ? problem : null;
        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());

        window.WaitForAssertion(() => Assert.Contains(problem.Message, Settled(window).Find(".cc-foot [role=status]").TextContent));
        Assert.Equal(0, _closed);
        Assert.Empty(Workspace.Project.Cards);
    }

    [Theory, MemberData(nameof(FrameProblems))]
    public void The_library_lists_every_card_when_a_frame_cannot_be_had(Exception problem)
    {
        foreach (var name in new[] { "Bad", "Good" })
        {
            var card = CustomCard.Create() with { Front = new CustomFace { Name = name } };
            _cards.Saved[card.Id] = card;
        }
        _renderer.Fails = (face, _) => face.Name == "Bad" ? problem : null;
        var window = Open();
        Do(window, () => Button(window, "Open from library"), e => e.Click());

        window.WaitForAssertion(() => Assert.Single(Settled(window).FindAll(".cc-saved img")));
        Assert.Equal(2, Settled(window).FindAll(".cc-saved li").Count);
    }

    [Theory, MemberData(nameof(FrameProblems))]
    public void A_preview_that_cannot_be_drawn_is_explained_and_comes_back(Exception problem)
    {
        _renderer.Fails = (_, dpi) => dpi > 100 ? problem : null;
        var window = Render<CreateCardWindow>(p => p.Add(w => w.Workspace, Workspace));
        window.WaitForAssertion(() => Assert.Contains("The preview couldn't be drawn.", window.Markup));

        _renderer.Fails = (_, _) => null;
        Do(window, () => Settled(window).Find("[aria-label=Red]"), e => e.Click());
        window.WaitForElement(".cc-picture");
    }

    [Theory, MemberData(nameof(FrameProblems))]
    public void Frames_that_cannot_be_had_do_not_hold_up_the_others(Exception problem)
    {
        var window = Open();
        Do(window, () => Settled(window).FindAll(".cc-more summary")[1], e => e.Click());
        Do(window, () => Settled(window).FindAll(".cc-more summary")[0], e => e.Click());
        window.WaitForAssertion(() => Assert.Equal(4, Settled(window).FindAll(".cc-style img").Count));

        var isLastDrawn = false;
        _renderer.Fails = (face, dpi) =>
        {
            isLastDrawn |= face.Style == "borderless" && face.Colour == CardColour.Red;
            return dpi < 100 && face.Style != "borderless" ? problem : null;
        };
        Do(window, () => Settled(window).Find("[aria-label=Red]"), e => e.Click());
        window.WaitForAssertion(() => Assert.True(isLastDrawn), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void More_frames_are_only_drawn_once_their_group_is_opened()
    {
        var window = Open();
        window.WaitForAssertion(() => Assert.Single(Settled(window).FindAll(".cc-style img")));
        Assert.Equal(["Showcase frames (1)", "Plain frames (2)"], Settled(window).FindAll(".cc-more summary").Select(s => s.TextContent));

        Do(window, () => Settled(window).Find(".cc-more summary"), e => e.Click());
        window.WaitForAssertion(() => Assert.Equal(2, Settled(window).FindAll(".cc-style img").Count));
    }

    [Fact]
    public void Frame_and_colour_are_chosen_from_pictures()
    {
        var window = Open();
        Do(window, () => Settled(window).FindAll(".cc-more summary")[1], e => e.Click());
        window.WaitForAssertion(() => Assert.Equal(3, Settled(window).FindAll(".cc-style img").Count));
        Do(window, () => Settled(window).FindAll(".cc-style input")[3], e => e.Change("on"));
        Do(window, () => Settled(window).Find("[aria-label=Red]"), e => e.Click());

        var face = Settled(window).FindComponent<CardEditor>().Instance.Face;
        Assert.Equal(("borderless", CardColour.Red), (face.Style, face.Colour));
        Assert.Equal("true", Settled(window).Find("[aria-label=Red]").GetAttribute("aria-pressed"));
    }
}

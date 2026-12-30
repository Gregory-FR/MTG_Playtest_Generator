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
using Playtest.UI.Features.Creator;
using Playtest.UI.State;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Creator;

public sealed class CreateCardWindowTests : AppTests
{
    private int _closed;

    public CreateCardWindowTests()
    {
        JSInterop.SetupModule("./_content/Playtest.UI/Features/Creator/ArtLayer.razor.js").Setup<double[]>("startDrag", _ => true).SetResult([0, 0, 630]); // 10 pixels per mm
    }

    private IRenderedComponent<CreateCardWindow> Open(CreateCardStart? start = null)
    {
        var window = Render<CreateCardWindow>(p => p.Add(w => w.Workspace, Workspace).Add(w => w.Start, start ?? new()).Add(w => w.OnClose, () => _closed++));
        window.WaitForElement(".cc-picture");
        return window;
    }

    // Clicks and typing may still be waiting their turn on a busy PC.
    private static IRenderedComponent<CreateCardWindow> Settled(IRenderedComponent<CreateCardWindow> window)
    {
        window.InvokeAsync(() => { }).Wait(TimeSpan.FromSeconds(10));
        return window;
    }

    // Finds and uses it in one turn, so the screen can't be redrawn in between.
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

    // A card on the sheet, open in the editor.
    private IRenderedComponent<CreateCardWindow> OpenCard(ArtRef? art = null, int copies = 1, FakeFinder? finder = null)
    {
        if (finder is not null) Services.AddSingleton<IArtFinder>(finder);
        Workspace.EditAsync(p => p.AddCards("Forest", copies));
        if (art is not null) Workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, art));
        return Open(new CreateCardStart { Card = Workspace.Project.Cards[0] });
    }

    private static void ShowFrames(IRenderedComponent<CreateCardWindow> window, bool others = false)
    {
        Do(window, () => Button(window, "Edit frame"), e => e.Click());
        if (others) Do(window, () => Settled(window).Find(".cc-more summary"), e => e.Click());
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
        Assert.Equal((ArtKind.Custom, "Granny Smith@800"), (art.Kind, Images.Images[art.LibraryKey!]));
        var saved = Assert.Single(Made.Saved.Values);
        Assert.Equal(art.Key, saved.Id.ToString());
        Assert.Equal(new CustomFace
        {
            Name = "Granny Smith", ManaCost = "2G", TypeLine = "Creature — Human", RulesText = "Reach", FlavorText = "Yum.", Power = "3", Toughness = "4", Artist = "Me",
            Style = "real-modern", // what new cards start with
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
        var slow = CreatorRenderer.Hold = new TaskCompletionSource();
        Do(window, () => PartNow(window, "Card name"), e => e.Click());
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Old"));
        Assert.True(SpinWait.SpinUntil(() => CreatorRenderer.Has("Old"), TimeSpan.FromSeconds(10)));
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Newer"));
        Do(window, () => Settled(window).Find(".cc-edit input"), e => e.Input("Newest"));

        CreatorRenderer.Hold = null;
        slow.SetResult();

        ShowsPicture(window, "Newest");
        Assert.False(CreatorRenderer.Has("Newer"));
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
        Do(window, () => Settled(window).Find(".dialog"), e => e.KeyDown("Escape")); // means no
        Assert.Empty(Settled(window).FindAll("[role=alertdialog]"));
        Assert.Equal(1, _closed);

        Do(window, () => Settled(window).Find("[aria-label=Close]"), e => e.Click());
        Do(window, () => Button(window, "Save to library"), e => e.Click());
        Assert.Equal(2, _closed);
        Assert.Equal("Granny", Assert.Single(Made.Saved.Values).Front.Name);
    }

    private static IElement Box(IRenderedComponent<CreateCardWindow> window, string label) =>
        Settled(window).FindAll(".cc-options label").Single(l => l.TextContent.Trim().StartsWith(label, StringComparison.Ordinal)).QuerySelector("input")!;

    [Fact]
    public void The_original_name_gets_a_box_of_its_own_below_the_card_name()
    {
        var window = Open();
        Do(window, () => Box(window, "Card name"), e => e.Input("Forest"));
        Do(window, () => Button(window, "Add original card name frame"), e => e.Click());
        Assert.Equal(("Forest", "Forest"), (Box(window, "Card name").GetAttribute("value"), Box(window, "Original card name").GetAttribute("value")));
        Do(window, () => Box(window, "Card name"), e => e.Input("Home"));
        ShowsPicture(window, "Home");
        Assert.Contains("Forest", Part(window, "Original card name").GetAttribute("aria-label"));

        Do(window, () => Settled(window).Find(".cc-foot form"), e => e.Submit());
        window.WaitForAssertion(() => Assert.Equal(1, _closed));
        Assert.Equal(("Forest", "Home"), (Workspace.Project.Cards[0].Name, Workspace.Project.Cards[0].Nickname));

        Do(window, () => Button(window, "Remove"), e => e.Click());
        Assert.Equal(("Home", null), (FaceIn(window).Name, FaceIn(window).Nickname));
    }

    [Fact]
    public void A_real_card_fills_in_every_box()
    {
        AddTerra();
        var window = Open();
        Do(window, () => Button(window, "Add original card name frame"), e => e.Click());
        FillInTerra(window);
        window.WaitForAssertion(() => Assert.Equal("Terra", Box(window, "Original card name").GetAttribute("value")));
        Assert.Equal("Terra", Box(window, "Card name").GetAttribute("value"));
        Assert.Equal("Trance", Settled(window).Find(".cc-rules textarea").GetAttribute("value"));
    }

    [Fact]
    public void Uploaded_art_goes_through_the_checks_and_refusals_are_explained()
    {
        var window = Open();
        Images.Reject = ImageRejection.NotAnImage;
        Settled(window).FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromText("bad", "bad.png"));
        window.WaitForAssertion(() => Assert.Contains("isn't a PNG", Settled(window).Find(".cc-side .warning").TextContent));
        Assert.Empty(Settled(window).FindAll(".cc-art[tabindex]"));

        Images.Reject = null;
        Settled(window).FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromText("good", "good.png"));
        window.WaitForElement(".cc-art[tabindex]");
        Assert.Equal("good", Assert.Single(Images.Images.Values));
        window.WaitForAssertion(() => Assert.Contains("Looks good to print", Settled(window).Markup));
    }

    [Fact]
    public void Art_can_be_dragged_zoomed_and_moved_with_the_keyboard()
    {
        var window = OpenCard();
        CustomFace Now() => Settled(window).FindComponent<CardEditor>().Instance.Face;
        window.WaitForElement(".cc-art[tabindex]");

        Do(window, () => window.Find(".cc-art[tabindex]"), e => e.PointerDown(new PointerEventArgs { ClientX = 100, ClientY = 100 }));
        Do(window, () => Settled(window).Find(".cc-art"), e => e.PointerMove(new PointerEventArgs { ClientX = 200, ClientY = 100 })); // 10 mm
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
        Do(window, () => Button(window, "Start over"), e => e.Click());
        Assert.Equal(ArtCrop.Automatic, Now().Crop);
    }

    [Fact]
    public void Art_can_be_cropped_by_dragging_its_edges_or_with_the_keyboard()
    {
        var window = OpenCard();
        window.WaitForElement(".cc-art[tabindex]");
        IElement Left() => Settled(window).Find(".cc-cut[aria-label^='Crop the left']");

        // The picture is 80 mm wide and starts at -10 mm.
        Do(window, Left, e => e.PointerDown(new PointerEventArgs { ClientX = 7, ClientY = 300 }));
        Do(window, Left, e => e.PointerMove(new PointerEventArgs { ClientX = 100, ClientY = 300 }));
        Do(window, Left, e => e.PointerUp(new PointerEventArgs()));
        Assert.Equal(20.0 / 80, FaceIn(window).Crop.CutLeft, 6);
        Assert.False(FaceIn(window).Crop.IsAutomatic);

        window.WaitForAssertion(() => Assert.Equal("10", Settled(window).Find(".cc-edge.on").GetAttribute("x")));
        Do(window, Left, e => e.KeyDown("ArrowRight"));
        Assert.Equal(21.0 / 80, FaceIn(window).Crop.CutLeft, 6);
        Do(window, () => Button(window, "Start over"), e => e.Click());
        Assert.False(FaceIn(window).Crop.IsCut);
    }

    [Fact]
    public void Layers_can_be_hidden_one_by_one_and_the_text_is_on_top()
    {
        var window = OpenCard();
        Assert.Equal(3, Settled(window).FindAll(".cc-picture").Count);
        Assert.Single(Settled(window).FindAll(".cc-parts .cc-picture"));
        window.WaitForElement(".cc-ghost image");

        Do(window, () => Button(window, "Text"), e => e.Click());
        Assert.Empty(Settled(window).FindAll(".cc-parts .cc-picture"));
        Do(window, () => Button(window, "Frame"), e => e.Click());
        Assert.Single(Settled(window).FindAll(".cc-picture"));
        Do(window, () => Button(window, "Art"), e => e.Click());
        Assert.Empty(Settled(window).FindAll(".cc-picture, .cc-ghost image"));
    }

    [Fact]
    public void See_through_boxes_are_made_solid_one_by_one()
    {
        CreatorRenderer.SeeThrough = FramePart.Title | FramePart.RealName;
        var window = OpenCard();
        window.WaitForAssertion(() => Assert.Equal(["Name", "Original name"], window.FindAll(".cc-solid button").Select(b => b.TextContent)));

        // Still offered once only the art was drawn again.
        Do(window, () => window.Find(".cc-zoom input"), e => e.Input("150"));
        window.WaitForAssertion(() => Assert.Contains(true, CreatorRenderer.ArtOnly));

        Do(window, () => window.Find(".cc-solid button"), e => e.Click());
        Assert.Equal(FramePart.Title, FaceIn(window).Solid);
        Assert.Equal(["true", "false"], window.FindAll(".cc-solid button").Select(b => b.GetAttribute("aria-pressed")));
        Do(window, () => window.Find(".cc-solid button"), e => e.Click());
        Assert.Equal(FramePart.None, FaceIn(window).Solid);
    }

    [Fact]
    public void Art_can_be_painted_in_front_of_the_frame_and_taken_back()
    {
        var window = OpenCard();
        window.WaitForElement(".cc-art[tabindex]");
        window.WaitForAssertion(() => Assert.False(Button(window, "Bring art forward").HasAttribute("disabled")));
        void Paint(params double[] points) => window.InvokeAsync(() => Settled(window).FindComponent<ArtLayer>().Instance.Painted(points));

        Do(window, () => Button(window, "Bring art forward"), e => e.Click());
        window.WaitForElement(".cc-board");
        Assert.Empty(window.FindAll(".cc-art[tabindex], .cc-cut"));
        Paint(10, 20, 30, 20);
        Do(window, () => Button(window, "Erase"), e => e.Click());
        Do(window, () => window.Find(".cc-zoom input"), e => e.Input("8"));
        Paint(10, 30);

        // The picture is 80 mm wide.
        window.WaitForAssertion(() => Assert.Equal([(4.0 / 80, false), (8.0 / 80, true)], FaceIn(window).InFront!.Select(s => (s.Width, s.IsErasing))));
        Assert.Equal(3, window.FindAll(".cc-line").Count); // and the one being made

        Do(window, () => window.Find(".cc"), e => e.KeyDown(new KeyboardEventArgs { Key = "z", CtrlKey = true }));
        Assert.Single(FaceIn(window).InFront!);
        Do(window, () => Button(window, "Clear"), e => e.Click());
        Assert.Null(FaceIn(window).InFront);
        Do(window, () => Button(window, "Undo"), e => e.Click());
        Assert.Single(FaceIn(window).InFront!);

        Do(window, () => window.Find(".cc"), e => e.KeyDown("Escape"));
        window.WaitForElement(".cc-art[tabindex]");
        Assert.Empty(window.FindAll(".cc-board"));
        Assert.Equal(0, _closed);

        // Another picture has other things on it.
        Settled(window).FindComponents<InputFile>()[0].UploadFiles(InputFileContent.CreateFromText("good", "good.png"));
        window.WaitForAssertion(() => Assert.Null(FaceIn(window).InFront));
    }

    [Fact]
    public void Art_of_a_whole_card_is_cropped_to_its_own_art_and_named_after_its_file()
    {
        var finder = new FakeFinder(ArtKind.Drive, FakeFinder.Option(ArtKind.Drive, "whole"), FakeFinder.Option(ArtKind.Drive, "bare", needsFrame: true));
        var window = OpenCard(FakeFinder.Option(ArtKind.Drive, "whole").Art, finder: finder);

        Assert.Equal(("My Drive/whole.png", true, true), (FaceIn(window).ArtName, FaceIn(window).Crop.IsCut, FaceIn(window).Crop.IsAutomatic));
        Assert.Null(Remaker.LastCurrent); // the text comes from the real card
        window.WaitForAssertion(() => Assert.Contains("Only a small preview", Settled(window).Markup));
        Assert.Equal(["whole"], finder.Previews);
        Assert.Empty(finder.Pulls);
    }

    [Fact]
    public void Art_without_a_frame_is_used_whole()
    {
        var bare = FakeFinder.Option(ArtKind.Drive, "bare", needsFrame: true);
        var window = OpenCard(bare.Art, finder: new FakeFinder(ArtKind.Drive, bare));
        Assert.Equal(("My Drive/bare.png", ArtCrop.Automatic), (FaceIn(window).ArtName, FaceIn(window).Crop));
    }

    [Fact]
    public void Moved_art_is_put_back_in_another_frame_and_remembered_for_its_own()
    {
        var window = OpenCard();
        Do(window, () => Settled(window).Find(".cc-zoom input"), e => e.Input("250"));
        ShowFrames(window);
        Assert.Equal("Show", Settled(window).FindAll(".cc-now strong")[1].TextContent);

        Do(window, () => Settled(window).Find(".cc-style:not(.on) input"), e => e.Change("on"));
        Assert.Equal(("real-modern", true, "art"), (FaceIn(window).Style, FaceIn(window).Crop.IsAutomatic, FaceIn(window).ArtKey));
        Assert.Equal("Modern", Settled(window).FindAll(".cc-now strong")[1].TextContent);
        Do(window, () => Settled(window).Find(".cc-style:not(.on) input"), e => e.Change("on"));
        Assert.Equal(("real-show", 2.5), (FaceIn(window).Style, FaceIn(window).Crop.Zoom));
    }

    [Fact]
    public void A_misspelt_real_card_is_taken_from_the_top_suggestion()
    {
        Database.Unknown.Add("Lanowar Elfs");
        ((FakeNames)Services.GetRequiredService<ICardNames>()).Index = new(["Llanowar Elves", "Forest"]);
        var window = Open();
        Do(window, () => Settled(window).Find(".cc-side form input"), e => e.Input("Lanowar Elfs"));
        Do(window, () => Settled(window).Find(".cc-side form"), e => e.Submit());
        Assert.Contains("Filled in from Llanowar Elves", Settled(window).Find(".cc-side form [role=status]").TextContent);
    }

    [Fact]
    public void A_real_cards_text_can_be_filled_in_and_never_silently_replaces_typing()
    {
        Database.Unknown.Add("Lanowar Elfs");
        Database.Card = _ => new CardInfo("Llanowar Elves", [new CardFace("Llanowar Elves", "{G}", "Creature — Elf Druid", "{T}: Add {G}.") { Power = "1", Toughness = "1" }]);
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

        Database.IsOffline = true;
        LookUp("llanowar elves");
        Do(window, () => Button(window, "Replace"), e => e.Click());
        Assert.Contains("can't be reached", Settled(window).Find(".cc-side form [role=status]").TextContent);
        Assert.Contains("My own type", Part(window, "Type line").GetAttribute("aria-label"));
    }

    private void AddTerra()
    {
        Database.Card = _ => new CardInfo("Terra", [new CardFace("Terra", "{R}", "Creature", "Trance")]) { SetSymbol = "pfic-m" };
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
    public void A_printing_keeps_its_own_set_symbol_and_its_name()
    {
        var window = OpenCard(new ArtRef(ArtKind.Scryfall, "key", "Final Fantasy #5"));
        Assert.Equal(("fin-r", "Final Fantasy #5 (Scryfall)"), (FaceIn(window).SetSymbol, FaceIn(window).ArtName));
        Assert.Contains("(the card's own)", Settled(window).Find(".cc-symbol-now").TextContent);
        Assert.Equal("key", Remaker.LastCurrent!.Key);
    }

    [Fact]
    public void Both_faces_share_a_symbol_and_a_plain_frame_that_was_chosen_stays()
    {
        AddTerra();
        var window = Open();
        ShowFrames(window, others: true);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_result_takes_the_place_of_one_card_or_of_every_copy(bool all)
    {
        var window = OpenCard(copies: 3);
        Assert.Contains("Change all 3 copies", Settled(window).Find(".cc-foot").TextContent);
        if (all) Do(window, () => Settled(window).Find(".cc-foot .tick input"), e => e.Change(true));
        Do(window, () => Button(window, "Use this card").ParentElement!, e => e.Submit());
        window.WaitForAssertion(() => Assert.Equal(1, _closed));

        ArtKind? other = all ? ArtKind.Custom : null;
        Assert.Equal([ArtKind.Custom, other, other], Workspace.Project.Cards.Select(c => c.Art?.Kind));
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
        Assert.Empty(Workspace.Project.Cards);
    }

    [Fact]
    public void Saved_cards_can_be_opened_copied_and_deleted_after_asking()
    {
        var old = CustomCard.Create() with { Front = new CustomFace { Name = "Old card" } };
        Made.Saved[old.Id] = old;
        var window = Open();
        Do(window, () => Button(window, "Open from library"), e => e.Click());
        Do(window, () => window.Find("[aria-label='Start a copy of Old card']"), e => e.Click());
        ShowsPicture(window, "Old card");
        Do(window, () => Button(window, "Save to library"), e => e.Click());
        Assert.Equal(2, Made.Saved.Count);

        Do(window, () => Button(window, "Open from library"), e => e.Click());
        Do(window, () => window.Find("[aria-label='Delete Old card']"), e => e.Click());
        Assert.Contains("keep their finished picture", Settled(window).Find(".cc-saved").TextContent);
        Do(window, () => Button(window, "Keep"), e => e.Click());
        Assert.Equal(2, Made.Saved.Count);
        Do(window, () => Settled(window).Find("[aria-label='Delete Old card']"), e => e.Click());
        Do(window, () => Settled(window).Find(".cc-saved .danger"), e => e.Click());
        Assert.Single(Made.Saved);
    }

    [Fact]
    public void A_full_disk_keeps_the_window_open_and_says_what_happened()
    {
        Made.DiskIsFull = true;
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
        CreatorRenderer.Fails = (_, dpi) => dpi == ICustomCardRenderer.PrintDpi ? problem : null;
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
            Made.Saved[card.Id] = card;
        }
        CreatorRenderer.Fails = (face, _) => face.Name == "Bad" ? problem : null;
        var window = Open();
        Do(window, () => Button(window, "Open from library"), e => e.Click());

        window.WaitForAssertion(() => Assert.Single(Settled(window).FindAll(".cc-saved img")));
        Assert.Equal(2, Settled(window).FindAll(".cc-saved li").Count);
    }

    [Theory, MemberData(nameof(FrameProblems))]
    public void A_preview_that_cannot_be_drawn_is_explained_and_comes_back(Exception problem)
    {
        CreatorRenderer.Fails = (_, dpi) => dpi > 100 ? problem : null;
        var window = Render<CreateCardWindow>(p => p.Add(w => w.Workspace, Workspace));
        window.WaitForAssertion(() => Assert.Contains("The preview couldn't be drawn.", window.Markup));

        CreatorRenderer.Fails = (_, _) => null;
        ShowFrames(window);
        Do(window, () => Settled(window).Find("[aria-label=Red]"), e => e.Click());
        window.WaitForElement(".cc-picture");
    }

    [Theory, MemberData(nameof(FrameProblems))]
    public void Frames_that_cannot_be_had_do_not_hold_up_the_others(Exception problem)
    {
        var window = Open();
        ShowFrames(window, others: true);
        window.WaitForAssertion(() => Assert.Equal(4, Settled(window).FindAll(".cc-style img").Count));

        var isLastDrawn = false;
        CreatorRenderer.Fails = (face, dpi) =>
        {
            isLastDrawn |= face.Style == "borderless" && face.Colour == CardColour.Red;
            return dpi < 100 && face.Style != "borderless" ? problem : null;
        };
        Do(window, () => Settled(window).Find("[aria-label=Red]"), e => e.Click());
        window.WaitForAssertion(() => Assert.True(isLastDrawn), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Frames_are_hidden_behind_a_button_and_only_drawn_once_shown()
    {
        var window = Open();
        Assert.Empty(Settled(window).FindAll(".cc-style, .swatch"));
        ShowFrames(window);
        window.WaitForAssertion(() => Assert.Equal(2, Settled(window).FindAll(".cc-style img").Count));
        Assert.Equal(["Modern", "Show"], Settled(window).FindAll(".cc-frames > .cc-styles .cc-style").Select(s => s.TextContent.Trim()));

        Do(window, () => Settled(window).Find(".cc-more summary"), e => e.Click());
        window.WaitForAssertion(() => Assert.Equal(4, Settled(window).FindAll(".cc-style img").Count));
        Do(window, () => Button(window, "Edit frame"), e => e.Click());
        Assert.Empty(Settled(window).FindAll(".cc-style"));
    }

    [Fact]
    public void Only_a_new_card_has_a_text_box_beside_it()
    {
        var window = Open();
        Do(window, () => Settled(window).Find(".cc-rules textarea"), e => e.Input("{T}: Add {G}."));
        Assert.Equal("{T}: Add {G}.", FaceIn(window).RulesText);
        Assert.Contains("{T}: Add {G}.", Part(window, "Rules").GetAttribute("aria-label"));
        Assert.Empty(Settled(OpenCard()).FindAll(".cc-rules"));
    }

    [Fact]
    public void The_glossary_shows_what_to_type_for_every_symbol()
    {
        var window = OpenCard();
        Assert.Empty(Settled(window).FindAll(".glossary"));
        Do(window, () => Button(window, "Glossary"), e => e.Click());
        var all = SymbolGlossary.Groups.Sum(g => g.Symbols.Count);
        window.WaitForAssertion(() => Assert.Equal(all, Settled(window).FindAll(".glossary img").Count));
        Assert.Contains("{W/U}White or blue", string.Concat(Settled(window).FindAll(".glossary dt, .glossary dd").Select(e => e.TextContent)));
        Do(window, () => Settled(window).Find("[aria-label='Symbol glossary'] [aria-label=Close]"), e => e.Click());
        Assert.Empty(Settled(window).FindAll(".glossary"));
        Assert.Equal(0, _closed); // the editor stays
    }

    [Fact]
    public void Frame_and_colour_are_chosen_from_pictures()
    {
        var window = Open();
        ShowFrames(window, others: true);
        window.WaitForAssertion(() => Assert.Equal(4, Settled(window).FindAll(".cc-style img").Count));
        Do(window, () => Settled(window).FindAll(".cc-style input")[3], e => e.Change("on"));
        Do(window, () => Settled(window).Find("[aria-label=Red]"), e => e.Click());

        var face = Settled(window).FindComponent<CardEditor>().Instance.Face;
        Assert.Equal(("borderless", CardColour.Red), (face.Style, face.Colour));
        Assert.Equal("true", Settled(window).Find("[aria-label=Red]").GetAttribute("aria-pressed"));
    }
}

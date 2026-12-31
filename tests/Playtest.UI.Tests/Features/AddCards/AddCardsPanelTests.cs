using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.UI.Features.AddCards;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.AddCards;

public sealed class AddCardsPanelTests : BunitContext
{
    private readonly FakeCardDatabase _cards = new();
    private readonly FakeNames _names = new();
    private readonly List<(string Name, int Copies)> _added = [];
    private int _batches;

    public AddCardsPanelTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<ICardDatabase>(_cards);
        Services.AddSingleton<ICardNames>(_names);
    }

    private IRenderedComponent<AddCardsPanel> Open() => Render<AddCardsPanel>(p => p.Add(d => d.OnAdd, cards =>
    {
        _added.AddRange(cards);
        _batches++;
    }));

    private static IElement Button(IRenderedComponent<AddCardsPanel> panel, string text) =>
        panel.FindAll("button").First(b => b.TextContent.Trim() == text);

    private static void Paste(IRenderedComponent<AddCardsPanel> panel, string list)
    {
        panel.Find("textarea").Input(list);
        panel.FindAll("form")[^1].Submit();
    }

    private static string Said(IRenderedComponent<AddCardsPanel> panel) => panel.FindAll("[role=status]")[^1].TextContent;

    [Fact]
    public void A_whole_decklist_is_added_in_one_step_with_the_sideboard_but_not_the_maybeboard()
    {
        var panel = Open();
        Assert.Empty(panel.FindAll("input[type=checkbox]"));

        Paste(panel, "4 Forest\n1 Fire // Ice\nSideboard\n2 Duress\nMaybeboard\n3 Opt");

        Assert.Equal([("Forest", 4), ("Fire // Ice", 1), ("Duress", 2)], _added);
        Assert.Equal(1, _batches);
        Assert.Contains("Added 7 cards. Left out 3 cards from the maybeboard.", Said(panel));
        Assert.Equal("", panel.Find("textarea").GetAttribute("value") ?? "");
    }

    [Fact]
    public void The_choice_of_sections_is_respected()
    {
        var panel = Open();
        panel.Find("textarea").Input("1 Forest\nSB: 2 Duress\nMaybeboard\n3 Opt");
        Assert.Equal([true, false], panel.FindAll("input[type=checkbox]").Select(c => c.HasAttribute("checked")));
        panel.FindAll("input[type=checkbox]")[0].Change(false);
        panel.FindAll("input[type=checkbox]")[1].Change(true);
        panel.FindAll("form")[^1].Submit();

        Assert.Equal([("Forest", 1), ("Opt", 3)], _added);
        Assert.Contains("Left out 2 cards from the sideboard", Said(panel));
    }

    [Fact]
    public void Names_that_are_not_found_can_be_corrected_added_anyway_or_left_out()
    {
        _cards.Unknown.UnionWith(["Forset", "My own card", "Junk"]);
        var panel = Open();
        Paste(panel, "2 Forset\n4 Island\n1 My own card\n1 Junk\n0 Swamp");

        Assert.Equal([("Island", 4)], _added);
        Assert.Contains("3 names weren't found", Said(panel));
        var fixes = panel.FindAll(".fixes li");
        Assert.Equal(["Line 1", "Line 3", "Line 4", "Line 5"], fixes.Select(f => f.QuerySelector("input")!.GetAttribute("aria-label")!));
        Assert.Contains("Copies must be", fixes[3].TextContent);

        fixes[2].QuerySelectorAll("button")[1].Click(); // Leave out, for Junk
        panel.FindAll(".fixes li")[1].QuerySelector("button")!.Click(); // Add anyway, for My own card
        Assert.Equal(("My own card", 1), _added[^1]);

        panel.FindAll(".fixes input")[0].Input("2 Forest");
        panel.FindAll("form")[1].Submit();
        Assert.Equal(("Forest", 2), _added[^1]);
        Assert.Equal("0 Swamp", Assert.Single(panel.FindAll(".fixes input")).GetAttribute("value"));
    }

    [Fact]
    public void A_single_misspelt_name_is_caught_too()
    {
        _cards.Unknown.Add("Forset");
        var panel = Open();
        panel.Find("input").Input("Forset");
        panel.Find("form").Submit();

        Assert.Empty(_added);
        Assert.Contains("1 name wasn't found", panel.Find("[role=status]").TextContent);
        Assert.Equal("1 Forset", panel.Find(".fixes input").GetAttribute("value"));
    }

    [Fact]
    public void A_misspelt_name_becomes_the_top_suggestion_and_says_so()
    {
        _cards.Unknown.UnionWith(["Forset", "lightnin", "My own card"]);
        _names.Index = new(["Forest", "Lightning Bolt", "Lightning Helix"]);
        var panel = Open();
        Paste(panel, "2 Forset\n4 Island\n1 lightnin\n1 My own card");

        Assert.Equal([("Forest", 2), ("Island", 4), ("Lightning Bolt", 1)], _added);
        Assert.Contains("Took “Forset” as Forest, “lightnin” as Lightning Bolt.", Said(panel));
        Assert.Equal("1 My own card", Assert.Single(panel.FindAll(".fixes input")).GetAttribute("value"));
    }

    [Fact]
    public void Without_a_connection_cards_can_be_tried_again_or_added_unchecked()
    {
        _cards.IsOffline = true;
        var panel = Open();
        Paste(panel, "4 Forest\n1 Opt");
        Assert.Empty(_added);
        Assert.Contains("can't be reached", panel.Find(".notice").TextContent);
        Assert.Contains("5 cards", panel.Find(".notice").TextContent);

        Button(panel, "Try again").Click();
        Assert.Empty(_added);

        Button(panel, "Add without checking").Click();
        Assert.Equal([("Forest", 4), ("Opt", 1)], _added);
        Assert.Empty(panel.FindAll(".notice"));
    }

    [Fact]
    public void A_name_that_is_not_found_on_a_second_try_still_says_which_line_it_was_on()
    {
        _cards.IsOffline = true;
        _cards.Unknown.Add("Forset");
        var panel = Open();
        Paste(panel, "4 Island\n1 Forset");
        _cards.IsOffline = false;
        Button(panel, "Try again").Click();

        Assert.Equal([("Island", 4)], _added);
        Assert.Equal("Line 2", panel.Find(".fixes input").GetAttribute("aria-label"));
    }

    [Fact]
    public void The_real_spelling_is_used_and_double_faced_cards_go_by_their_front()
    {
        _cards.Card = name => name == "day"
            ? new CardInfo("Day // Night", [new CardFace("Day", "", "", ""), new CardFace("Night", "", "", "")]) { IsDoubleFaced = true }
            : new CardInfo("Fire // Ice", [new CardFace("Fire", "", "", ""), new CardFace("Ice", "", "", "")]);
        Paste(Open(), "1 day\n1 fire/ice");
        Assert.Equal([("Day", 1), ("Fire // Ice", 1)], _added);
    }

    [Fact]
    public void An_empty_or_enormous_list_is_explained()
    {
        var panel = Open();
        Paste(panel, " \n");
        Assert.Contains("Paste a decklist first", Said(panel));

        Paste(panel, string.Join('\n', Enumerable.Repeat("999 Forest", 3)));
        Assert.Contains("more than 2000 cards", Said(panel));
        Assert.Empty(_added);
        Assert.Contains("999 Forest", panel.Find("textarea").GetAttribute("value"));
    }

    private static string[] Offered(IRenderedComponent<AddCardsPanel> panel) => [.. panel.FindAll("[role=option] span:first-child").Select(o => o.TextContent)];

    [Fact]
    public void Typing_offers_real_names_and_Enter_adds_the_marked_one()
    {
        _names.Index = new(["Mizzium Mortars", "Mizzium Meddler", "Forest"]);
        var panel = Open();
        panel.Find("#add-card").Input("2 mizz");
        Assert.Equal(["Mizzium Meddler", "Mizzium Mortars"], Offered(panel));

        panel.Find("#add-card").KeyDown("ArrowDown");
        Assert.Equal("true", panel.FindAll("[role=option]")[1].GetAttribute("aria-selected"));
        panel.Find("form").Submit();

        Assert.Equal([("Mizzium Mortars", 2)], _added);
        Assert.Empty(Offered(panel));
        Assert.Equal("", panel.Find("#add-card").GetAttribute("value") ?? "");
    }

    [Fact]
    public void Enter_adds_the_name_the_mouse_is_on_and_the_arrows_carry_on_from_there()
    {
        _names.Index = new(["Sol Ring", "Sol Talisman", "Solemn Simulacrum"]);
        var panel = Open();
        panel.Find("#add-card").Input("sol");
        panel.FindAll("[role=option]")[1].MouseMove();
        Assert.Equal([false, true, false], panel.FindAll("[role=option]").Select(o => o.GetAttribute("aria-selected") == "true"));
        panel.Find("form").Submit();
        Assert.Equal(("Sol Talisman", 1), _added[^1]);

        panel.Find("#add-card").Input("sol");
        panel.FindAll("[role=option]")[1].MouseMove();
        panel.Find("#add-card").KeyDown("ArrowDown");
        panel.Find("form").Submit();
        Assert.Equal(("Solemn Simulacrum", 1), _added[^1]);
    }

    [Fact]
    public void A_long_list_scrolls_to_the_marked_name()
    {
        JSInterop.SetupModule("./_content/Playtest.UI/Features/AddCards/AddCardsPanel.razor.js").Mode = JSRuntimeMode.Loose;
        _names.Index = new(Enumerable.Range(10, 40).Select(n => $"Engine {n}"));
        var panel = Open();
        panel.Find("#add-card").Input("engine");
        Assert.Equal(40, Offered(panel).Length);
        panel.Find("#add-card").KeyDown("ArrowUp");
        Assert.Equal("add-card-39", panel.Find("#add-card").GetAttribute("aria-activedescendant"));
        Assert.Equal(2, JSInterop.Invocations["showMarked"].Count); // once typed, once moved
    }

    [Fact]
    public void The_arrows_go_round_and_bring_a_closed_list_back()
    {
        _names.Index = new(["Sol Ring", "Solemn Simulacrum"]);
        var panel = Open();
        panel.Find("#add-card").Input("sol");
        panel.Find("#add-card").KeyDown("ArrowUp");
        Assert.Equal("true", panel.FindAll("[role=option]")[1].GetAttribute("aria-selected"));
        panel.Find("#add-card").KeyDown("Escape");
        panel.Find("#add-card").KeyDown("ArrowDown");
        Assert.Equal(["Sol Ring", "Solemn Simulacrum"], Offered(panel));
    }

    [Fact]
    public void A_suggestion_can_be_clicked_and_Escape_leaves_what_was_typed()
    {
        _names.Index = new(["Sol Ring", "Solemn Simulacrum"]);
        var panel = Open();
        panel.Find("#add-card").Input("sol");
        panel.FindAll("[role=option]")[1].Click();
        Assert.Equal(("Solemn Simulacrum", 1), _added[^1]);

        panel.Find("#add-card").Input("sol");
        panel.Find("#add-card").KeyDown("Escape");
        Assert.Empty(Offered(panel));
        panel.Find("form").Submit();
        Assert.Equal(("sol", 1), _added[^1]);
    }
}

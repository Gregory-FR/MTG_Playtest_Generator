using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.UI.Components;

namespace Playtest.UI.Tests;

public sealed class AddCardsDialogTests : BunitContext
{
    private readonly FakeCards _cards = new();
    private readonly List<(string Name, int Copies)> _added = [];
    private int _batches;

    public AddCardsDialogTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<ICardDatabase>(_cards);
    }

    private IRenderedComponent<AddCardsDialog> Open() => Render<AddCardsDialog>(p => p.Add(d => d.OnAdd, cards =>
    {
        _added.AddRange(cards);
        _batches++;
    }));

    private static IElement Button(IRenderedComponent<AddCardsDialog> dialog, string text) =>
        dialog.FindAll("button").First(b => b.TextContent.Trim() == text);

    private static void Paste(IRenderedComponent<AddCardsDialog> dialog, string list)
    {
        dialog.Find("textarea").Input(list);
        dialog.FindAll("form")[^1].Submit();
    }

    private static string Said(IRenderedComponent<AddCardsDialog> dialog) => dialog.FindAll("[role=status]")[^1].TextContent;

    [Fact]
    public void A_whole_decklist_is_added_in_one_step_with_the_sideboard_but_not_the_maybeboard()
    {
        var dialog = Open();
        Assert.Equal([true, false], dialog.FindAll("input[type=checkbox]").Select(c => c.HasAttribute("checked")));

        Paste(dialog, "4 Forest\n1 Fire // Ice\nSideboard\n2 Duress\nMaybeboard\n3 Opt");

        Assert.Equal([("Forest", 4), ("Fire // Ice", 1), ("Duress", 2)], _added);
        Assert.Equal(1, _batches);
        Assert.Contains("Added 7 cards. Left out 3 cards from the maybeboard.", Said(dialog));
        Assert.Equal("", dialog.Find("textarea").GetAttribute("value") ?? "");
    }

    [Fact]
    public void The_choice_of_sections_is_respected()
    {
        var dialog = Open();
        dialog.FindAll("input[type=checkbox]")[0].Change(false);
        dialog.FindAll("input[type=checkbox]")[1].Change(true);
        Paste(dialog, "1 Forest\nSB: 2 Duress\nMaybeboard\n3 Opt");

        Assert.Equal([("Forest", 1), ("Opt", 3)], _added);
        Assert.Contains("Left out 2 cards from the sideboard", Said(dialog));
    }

    [Fact]
    public void Names_that_are_not_found_can_be_corrected_added_anyway_or_left_out()
    {
        _cards.Unknown.UnionWith(["Forset", "My own card", "Junk"]);
        var dialog = Open();
        Paste(dialog, "2 Forset\n4 Island\n1 My own card\n1 Junk\n0 Swamp");

        Assert.Equal([("Island", 4)], _added);
        Assert.Contains("3 names weren't found", Said(dialog));
        var fixes = dialog.FindAll(".fixes li");
        Assert.Equal(["Line 1", "Line 3", "Line 4", "Line 5"], fixes.Select(f => f.QuerySelector("input")!.GetAttribute("aria-label")!));
        Assert.Contains("Copies must be", fixes[3].TextContent);

        fixes[2].QuerySelectorAll("button")[1].Click(); // leave out Junk
        dialog.FindAll(".fixes li")[1].QuerySelector("button")!.Click(); // add my own card anyway
        Assert.Equal(("My own card", 1), _added[^1]);

        dialog.FindAll(".fixes input")[0].Input("2 Forest");
        dialog.FindAll("form")[1].Submit();
        Assert.Equal(("Forest", 2), _added[^1]);
        Assert.Equal("0 Swamp", Assert.Single(dialog.FindAll(".fixes input")).GetAttribute("value"));
    }

    [Fact]
    public void A_single_misspelt_name_is_caught_too()
    {
        _cards.Unknown.Add("Forset");
        var dialog = Open();
        dialog.Find("input").Input("Forset");
        dialog.Find("form").Submit();

        Assert.Empty(_added);
        Assert.Contains("1 name wasn't found", dialog.Find("[role=status]").TextContent);
        Assert.Equal("1 Forset", dialog.Find(".fixes input").GetAttribute("value"));
    }

    [Fact]
    public void Without_a_connection_cards_can_be_tried_again_or_added_unchecked()
    {
        _cards.IsOffline = true;
        var dialog = Open();
        Paste(dialog, "4 Forest\n1 Opt");
        Assert.Empty(_added);
        Assert.Contains("can't be reached", dialog.Find(".notice").TextContent);
        Assert.Contains("5 cards", dialog.Find(".notice").TextContent);

        Button(dialog, "Try again").Click();
        Assert.Empty(_added);

        Button(dialog, "Add without checking").Click();
        Assert.Equal([("Forest", 4), ("Opt", 1)], _added);
        Assert.Empty(dialog.FindAll(".notice"));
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
        var dialog = Open();
        Paste(dialog, " \n");
        Assert.Contains("Paste a decklist first", Said(dialog));

        Paste(dialog, string.Join('\n', Enumerable.Repeat("999 Forest", 3)));
        Assert.Contains("more than 2000 cards", Said(dialog));
        Assert.Empty(_added);
        Assert.Contains("999 Forest", dialog.Find("textarea").GetAttribute("value")); // kept, so it can be corrected
    }
}

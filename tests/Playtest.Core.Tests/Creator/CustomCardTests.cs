using System.Collections.Immutable;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Projects;

namespace Playtest.Core.Tests.Creator;

public class CustomCardTests
{
    [Theory]
    [InlineData("{2}{G}{G}", "2 G G")]
    [InlineData("2gg", "2 G G")]
    [InlineData("10WU", "10 W U")]
    [InlineData(" x r {w/u} ", "X R W/U")]
    [InlineData("{G/P}3", "G/P 3")]
    [InlineData("", "")]
    [InlineData("{", "")]
    [InlineData("{}{ }", "")]
    [InlineData("1{B", "1 B")]
    public void Mana_costs_can_be_typed_either_way(string typed, string expected) =>
        Assert.Equal(expected, string.Join(' ', ManaText.Cost(typed)));

    [Theory]
    [InlineData("{2}{R}", "Creature", CardColour.Red)]
    [InlineData("{G}{U}", "Creature", CardColour.Gold)]
    [InlineData("{W/U}", "Creature", CardColour.Gold)]
    [InlineData("{G/P}", "Creature", CardColour.Green)]
    [InlineData("{3}", "Artifact Creature — Golem", CardColour.Artifact)]
    [InlineData("{3}", "Creature — Eldrazi", CardColour.Colourless)]
    [InlineData("", "Basic Land — Forest", CardColour.Land)]
    [InlineData("{B}", "Artifact", CardColour.Black)]
    public void The_frame_colour_follows_the_cost_and_type_until_one_is_chosen(string cost, string type, CardColour expected)
    {
        var face = new CustomFace { ManaCost = cost, TypeLine = type };
        Assert.Equal(expected, CardColours.For(face));
        Assert.Equal(CardColour.White, CardColours.For(face with { Colour = CardColour.White }));
    }

    [Fact]
    public void The_bottom_corner_holds_whatever_the_card_needs()
    {
        var creature = new CustomFace().WithStats(StatsKind.PowerToughness, " 1+* / 4 ");
        Assert.Equal(("1+*", "4", "1+*/4"), (creature.Power, creature.Toughness, creature.Stats));
        Assert.Equal("", creature.WithStats(StatsKind.PowerToughness, "").Stats);

        Assert.Equal(StatsKind.Loyalty, new CustomFace { TypeLine = "Legendary Planeswalker — Ilse" }.StatsKind);
        Assert.Equal(StatsKind.Defense, new CustomFace { TypeLine = "Battle — Siege" }.StatsKind);
        Assert.Equal("5", new CustomFace().WithStats(StatsKind.Loyalty, "5").Stats);
    }

    [Theory]
    [InlineData("Token Creature — Fox", FrameStyleIds.Token)]
    [InlineData("Legendary Planeswalker — Ilse", FrameStyleIds.Planeswalker)]
    [InlineData("Enchantment — Saga", FrameStyleIds.Saga)]
    [InlineData("Basic Land — Forest", FrameStyleIds.Land)]
    [InlineData("Land Creature — Forest Dryad", FrameStyleIds.Standard)]
    [InlineData("Instant", FrameStyleIds.Standard)]
    public void Each_type_has_a_frame_that_suits_it(string type, string style) => Assert.Equal(style, FrameStyleIds.For(new CustomFace { TypeLine = type }));

    [Fact]
    public void Starting_from_a_real_card_fills_in_text_and_keeps_the_art_and_nickname()
    {
        var card = CustomCard.Create() with { Front = new CustomFace { Nickname = "Gran", ArtKey = "art", Artist = "Me", Crop = new(2), Power = "9", Toughness = "9" } };
        var real = new CardInfo("Ilse", [new CardFace("Ilse", "{2}{W}", "Planeswalker — Ilse", "+1: Draw.") { Loyalty = "4", FlavorText = "Hm." }]) { Colors = "W" };

        var filled = card.StartFrom(real);

        Assert.Equal(card.Id, filled.Id);
        Assert.Equal(new CustomFace
        {
            Name = "Ilse", Nickname = "Gran", ManaCost = "{2}{W}", TypeLine = "Planeswalker — Ilse", RulesText = "+1: Draw.", FlavorText = "Hm.",
            Loyalty = "4", Style = FrameStyleIds.Planeswalker, ArtKey = "art", Artist = "Me", Crop = new(2),
        }, filled.Front);
        Assert.Null(filled.Back);
    }

    [Fact]
    public void Double_faced_cards_get_a_second_face_and_split_cards_stay_on_one()
    {
        ImmutableList<CardFace> faces = [new("Day", "{G}", "Creature — Human", "One."), new("Night", "", "Creature — Wolf", "Two.")];

        var doubleFaced = CustomCard.Create().StartFrom(new CardInfo("Day // Night", faces) { IsDoubleFaced = true, Colors = "G", SetSymbol = "khm-r" });
        Assert.Equal(("khm-r", "khm-r"), (doubleFaced.Front.SetSymbol, doubleFaced.Back!.SetSymbol));
        Assert.Equal(("Day", "Night"), (doubleFaced.Front.Name, doubleFaced.Back!.Name));

        var split = CustomCard.Create().StartFrom(new CardInfo("Day // Night", faces) { Colors = "G" });
        Assert.Null(split.Back);
        Assert.Equal("Day // Night", split.Front.Name);
        Assert.Contains("One.\nNight", split.Front.RulesText);
        Assert.EndsWith("Two.", split.Front.RulesText);
    }

    [Fact]
    public void A_real_card_with_a_colour_but_no_cost_keeps_its_colour()
    {
        var filled = CustomCard.Create().StartFrom(new CardInfo("Vision", [new CardFace("Vision", "", "Sorcery", "Suspend 4")]) { Colors = "U" });
        Assert.Equal(CardColour.Blue, CardColours.For(filled.Front));
    }

    [Fact]
    public void Adding_to_a_project_makes_separate_cards_that_need_nothing_from_the_card_library()
    {
        var card = CustomCard.Create();
        var face = new CustomFace { Name = " Forest ", Nickname = "Home" };

        var project = Project.Create().AddFinished([new(card.Id, face, "front"), new(card.Id, face with { Name = "Back", Nickname = "" }, "second", IsSecondFace: true)], 2);

        Assert.Equal(["Forest", "Forest", "Back", "Back"], project.Cards.Select(c => c.Name));
        Assert.Equal(4, project.Cards.Select(c => c.Id).Distinct().Count());
        Assert.Equal(("Home", ArtKind.Custom, card.Id.ToString("D"), "front"),
            (project.Cards[0].Nickname, project.Cards[0].Art!.Kind, project.Cards[0].Art!.Key, project.Cards[0].Art!.LibraryKey));
        Assert.True(project.Cards[0].Art!.IsReadyToPrint);
        Assert.Null(project.Cards[2].Nickname);
        Assert.NotEqual(project.Cards[0].Art!.Key, project.Cards[2].Art!.Key);
        Assert.Throws<ArgumentOutOfRangeException>(() => project.AddFinished([], 0));
    }

    [Fact]
    public void Replacing_changes_one_card_and_a_card_that_has_gone_changes_nothing()
    {
        var project = Project.Create().AddCards("Forest", 3);
        var finished = new FinishedFace(Guid.NewGuid(), new CustomFace { Name = "Forest", Nickname = "Home" }, "key");

        var changed = project.ReplaceWithFinished(project.Cards[1].Id, finished);

        Assert.Equal([null, "Home", null], changed.Cards.Select(c => c.Nickname));
        Assert.Equal(project.Cards.Select(c => c.Id), changed.Cards.Select(c => c.Id));
        Assert.Same(project, project.ReplaceWithFinished(Guid.NewGuid(), finished));
    }

    [Fact]
    public void Finished_art_tells_which_face_of_which_card_it_is()
    {
        var id = Guid.NewGuid();
        Assert.Equal((id, false), FinishedFace.SourceOf(new FinishedFace(id, new(), "picture").Art));
        Assert.Equal((id, true), FinishedFace.SourceOf(new FinishedFace(id, new(), "picture", IsSecondFace: true).Art));
        Assert.Null(FinishedFace.SourceOf(new ArtRef(ArtKind.Custom, "no card/2", "")));
    }
}

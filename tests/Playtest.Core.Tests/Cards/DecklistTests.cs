using Playtest.Core.Cards;

namespace Playtest.Core.Tests.Cards;

public class DecklistTests
{
    private static (int, string) One(string line)
    {
        var list = Decklist.Parse(line);
        Assert.Empty(list.Problems);
        var card = Assert.Single(list.Cards);
        return (card.Copies, card.Name);
    }

    [Theory]
    [InlineData("4 Stomping Ground", 4, "Stomping Ground")]
    [InlineData("4x Stomping Ground", 4, "Stomping Ground")]
    [InlineData("4X Stomping Ground", 4, "Stomping Ground")]
    [InlineData("4xStomping Ground", 4, "Stomping Ground")]
    [InlineData("  Stomping Ground  ", 1, "Stomping Ground")]
    [InlineData("1 Ghalta, Primal Hunger (RIX) 130", 1, "Ghalta, Primal Hunger")]
    [InlineData("1 Ghalta, Primal Hunger (rix) 130a", 1, "Ghalta, Primal Hunger")]
    [InlineData("1 Ghalta, Primal Hunger (RIX)", 1, "Ghalta, Primal Hunger")]
    [InlineData("1 Ghalta, Primal Hunger (PLST) RIX-130 *F*", 1, "Ghalta, Primal Hunger")]
    [InlineData("2 Forest *F* *E*", 2, "Forest")]
    [InlineData("2 Forest (SLD) 63★ # favourite", 2, "Forest")]
    [InlineData("2x Forest (sld) 63 [Land] ^Have,#37d67a^", 2, "Forest")]
    [InlineData("4 X", 4, "X")]
    [InlineData("1 Hazmat Suit (Used)", 1, "Hazmat Suit (Used)")]
    [InlineData("1 B.F.M. (Big Furry Monster)", 1, "B.F.M. (Big Furry Monster)")]
    [InlineData("1 +2 Mace", 1, "+2 Mace")]
    [InlineData("1 Goblin 1/1", 1, "Goblin 1/1")]
    [InlineData("1 Lim-Dûl’s Vault", 1, "Lim-Dûl's Vault")]
    [InlineData("1 Commander's Sphere", 1, "Commander's Sphere")]
    public void Usual_ways_of_writing_a_card_are_understood(string line, int copies, string name) =>
        Assert.Equal((copies, name), One(line));

    [Theory]
    [InlineData("4 Fire // Ice")]
    [InlineData("4 Fire / Ice")]
    [InlineData("4 Fire/Ice")]
    [InlineData("4 Fire // Ice (MH2) 290")]
    public void A_split_card_is_not_a_comment(string line) => Assert.Equal((4, "Fire // Ice"), One(line));

    [Fact]
    public void Headings_choose_the_section()
    {
        var list = Decklist.Parse("""
            About
            Name My deck

            Commander
            1 A
            Deck:
            Creatures (1)
            1 B
            SB: 2 C
            1 D
            SIDEBOARD (15)
            1 E
            // Maybeboard
            1 F
            1 G [Sideboard]
            """);

        Assert.Empty(list.Problems);
        Assert.Equal(
            [
                ("A", DeckSection.Commander), ("B", DeckSection.Deck), ("C", DeckSection.Sideboard), ("D", DeckSection.Deck),
                ("E", DeckSection.Sideboard), ("F", DeckSection.Maybeboard), ("G", DeckSection.Sideboard),
            ],
            list.Cards.Select(c => (c.Name, c.Section)));
    }

    [Fact]
    public void Lines_that_make_no_sense_are_reported_with_their_number()
    {
        var list = Decklist.Parse("// my deck\r\n\r\n4 Forest\r\n0 Island\r\n----\r\n7\r\n1000 Swamp\r\n4x\r\n99999999999999 Plains\r\n# end");

        Assert.Equal((3, "Forest"), (Assert.Single(list.Cards).Line, list.Cards[0].Name));
        Assert.Equal([(4, "0 Island"), (5, "----"), (6, "7"), (7, "1000 Swamp"), (8, "4x"), (9, "99999999999999 Plains")],
            list.Problems.Select(p => (p.Line, p.Text)));
        Assert.All(list.Problems, p => Assert.NotEmpty(p.Reason));
    }

    [Fact]
    public void Every_line_is_a_card_a_problem_or_knowingly_skipped()
    {
        var list = Decklist.Parse(new string('x', 5000) + "\n1 a\u0001b\n1 Forest");
        Assert.Equal((1, 2), (list.Cards.Count, list.Problems.Count));
    }

    [Theory]
    [InlineData("lim-dul's vault", "Lim-Dûl's Vault")]
    [InlineData("fire/ice", "Fire // Ice")]
    [InlineData("Aether Vial", "Æther Vial")]
    public void Names_are_compared_without_accents_or_punctuation(string typed, string real) =>
        Assert.Equal(CardNames.Key(real), CardNames.Key(typed));

    [Fact]
    public void Names_made_of_symbols_still_differ() => Assert.NotEqual(CardNames.Key("_____"), CardNames.Key("???"));
}

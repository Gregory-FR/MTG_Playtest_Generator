using Playtest.Core.Cards;

namespace Playtest.Core.Tests.Cards;

public sealed class CardNameTests
{
    private static readonly CardNameIndex Index = new(["Lightning Bolt", "Boltwing Marauder", "Firebolt", "Bolt", "Lim-D\u00fbl's Vault", "Fire // Ice"]);

    [Theory]
    [InlineData("bolt", "Bolt|Lightning Bolt|Boltwing Marauder|Firebolt")]
    [InlineData("LIM DUL", "Lim-D\u00fbl's Vault")]
    [InlineData("ice", "Fire // Ice")]
    [InlineData("lightning bo", "Lightning Bolt")]
    [InlineData("b", "")]
    [InlineData(" ", "")]
    [InlineData("zzz", "")]
    public void The_likeliest_names_come_first(string typed, string expected) =>
        Assert.Equal(expected, string.Join('|', Index.Best(typed, 8)));

    [Theory]
    [InlineData("Lightnig Bolt", "Lightning Bolt")]
    [InlineData("lihgtning blot", "Lightning Bolt")]
    [InlineData("Lightinng", "Lightning Bolt")]
    [InlineData("Fierbolt", "Firebolt")]
    [InlineData("Botl", "Bolt|Boltwing Marauder")]
    [InlineData("Btl", "")]
    [InlineData("My own card", "")]
    public void Small_slips_still_find_the_name(string typed, string expected) =>
        Assert.Equal(expected, string.Join('|', Index.Best(typed, 8)));

    [Fact]
    public void No_more_are_given_than_asked_for() => Assert.Equal(["Bolt", "Lightning Bolt"], Index.Best("bolt", 2));

    [Theory]
    [InlineData("engine", "Wurmcoil Engine|Tiller Engine|Dragon Engine|Engine Rat|Goblin Engineer|Bioengineered Future")]
    [InlineData("tiller", "Tiller Engine|Goblin Artillery")]
    [InlineData("explorer", "Icetill Explorer|Explorer's Scope")]
    [InlineData("till", "Tiller Engine|Icetill Explorer|Goblin Artillery")]
    [InlineData("explorer icetill", "Icetill Explorer")]
    [InlineData("eng till", "Tiller Engine")]
    [InlineData("explorers", "Explorer's Scope")]
    [InlineData("explorer\u2019s sc", "Explorer's Scope")]
    [InlineData("eng zzz", "")]
    public void Any_part_of_a_name_finds_it_whole_words_first_and_then_the_most_played(string typed, string expected)
    {
        var index = new CardNameIndex(
            ["Bioengineered Future", "Dragon Engine", "Engine Rat", "Explorer's Scope", "Goblin Artillery", "Goblin Engineer", "Icetill Explorer", "Tiller Engine", "Wurmcoil Engine"],
            ["Not A Card", "Icetill Explorer", "Wurmcoil Engine", "Goblin Engineer", "Tiller Engine"]);
        Assert.Equal(expected, string.Join('|', index.Best(typed, 8)));
    }

    [Fact]
    public void A_short_word_does_not_hide_the_name_it_is_the_start_of() =>
        Assert.Equal(["Forest", "Go for the Throat"], new CardNameIndex(["Go for the Throat", "Forest"], ["Forest", "Go for the Throat"]).Best("for", 8));

    [Theory]
    [InlineData("4 Forest", 4, "Forest")]
    [InlineData(" 4x  Forest ", 4, "Forest")]
    [InlineData("0 Forest", 0, "Forest")]
    [InlineData("Forest", 1, "Forest")]
    [InlineData("17-Year Cicadas", 1, "17-Year Cicadas")]
    [InlineData("1996 World Champion", 1, "1996 World Champion")]
    [InlineData("4", 1, "4")]
    public void A_number_in_front_is_how_many(string typed, int copies, string name) =>
        Assert.Equal((copies, name), CardNames.WithCopies(typed));
}

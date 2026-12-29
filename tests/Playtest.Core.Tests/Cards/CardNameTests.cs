using Playtest.Core.Cards;

namespace Playtest.Core.Tests.Cards;

public sealed class CardNameTests
{
    private static readonly CardNameIndex Index = new(["Lightning Bolt", "Boltwing Marauder", "Firebolt", "Bolt", "Lim-D\u00fbl's Vault", "Fire // Ice"]);

    [Theory]
    [InlineData("bolt", "Bolt|Boltwing Marauder|Lightning Bolt|Firebolt")]
    [InlineData("LIM DUL", "Lim-D\u00fbl's Vault")]
    [InlineData("ice", "Fire // Ice")]
    [InlineData("lightning bo", "Lightning Bolt")]
    [InlineData("b", "")]
    [InlineData(" ", "")]
    [InlineData("zzz", "")]
    public void The_likeliest_names_come_first(string typed, string expected) =>
        Assert.Equal(expected, string.Join('|', Index.Best(typed, 8)));

    [Fact]
    public void No_more_are_given_than_asked_for() => Assert.Equal(["Bolt", "Boltwing Marauder"], Index.Best("bolt", 2));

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

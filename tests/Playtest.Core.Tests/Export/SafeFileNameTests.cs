using Playtest.Core.Export;

namespace Playtest.Core.Tests.Export;

public class SafeFileNameTests
{
    [Theory]
    [InlineData("Stomping Ground", "Stomping Ground")]
    [InlineData("Fire // Ice", "Fire - Ice")]
    [InlineData("Kongming, \"Sleeping Dragon\"", "Kongming, 'Sleeping Dragon'")]
    [InlineData("Lim-Dûl's Vault", "Lim-Dûl's Vault")]
    [InlineData("..\\..\\Windows", "..-..-Windows")]
    [InlineData("a:b*c?d<e>f|g", "a-b-c-d-e-f-g")]
    [InlineData("Ends with dots. . ", "Ends with dots")]
    [InlineData("tab\there\u202Egnp", "tabheregnp")]
    [InlineData("CON", "_CON")]
    [InlineData("con.txt", "_con.txt")]
    [InlineData("Lpt1", "_Lpt1")]
    [InlineData("COM¹", "_COM¹")]
    [InlineData("Conqueror", "Conqueror")]
    [InlineData("...", "Card")]
    [InlineData("???", "Card")]
    [InlineData("", "Card")]
    public void Names_become_ones_windows_accepts(string name, string expected) =>
        Assert.Equal(expected, SafeFileName.From(name, "Card"));

    [Fact]
    public void Long_names_are_shortened_without_splitting_a_character()
    {
        Assert.Equal(new string('a', 60), SafeFileName.From(new string('a', 500), "Card"));
        Assert.Equal(new string('a', 59), SafeFileName.From(new string('a', 59) + "🐉🐉", "Card"));
        Assert.Equal(new string('a', 59), SafeFileName.From(new string('a', 59) + " bcd", "Card"));
    }
}

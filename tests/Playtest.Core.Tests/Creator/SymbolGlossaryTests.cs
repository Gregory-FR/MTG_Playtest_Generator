using Playtest.Core.Creator;

namespace Playtest.Core.Tests.Creator;

public class SymbolGlossaryTests
{
    [Fact]
    public void Every_abbreviation_is_read_as_one_symbol_when_typed()
    {
        var all = SymbolGlossary.Groups.SelectMany(g => g.Symbols).ToArray();
        Assert.Equal(all.Length, all.Select(s => s.Code).Distinct().Count());
        Assert.Equal(all.Length, all.Select(s => s.Name).Distinct().Count());
        Assert.All(all, s => Assert.Equal((s.Code, s.Code.Length + 2), ManaText.SymbolAt($"{{{s.Code}}}", 0)));
    }
}

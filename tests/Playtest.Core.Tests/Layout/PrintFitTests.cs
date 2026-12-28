using Playtest.Core.Layout;

namespace Playtest.Core.Tests.Layout;

public class PrintFitTests
{
    [Theory]
    [InlineData(744, 1039, 300, false)]   // a bare card
    [InlineData(819, 1114, 300, false)]   // with bleed, so the card inside is no sharper
    [InlineData(2184, 2972, 800, false)]
    [InlineData(500, 700, 202, false)]    // 5 x 7 is close enough to a card's shape
    [InlineData(1000, 1000, 269, true)]
    [InlineData(1100, 788, 212, true)]    // sideways
    public void Print_quality_and_shape_are_judged_at_card_size(int width, int height, double dpi, bool stretched)
    {
        var fit = PrintFit.Of(width, height, CardFormat.Standard);
        Assert.Equal(dpi, fit.Dpi, 1.0);
        Assert.Equal(stretched, fit.IsStretched);
        Assert.Equal(dpi < 300, fit.IsLowQuality);
    }
}

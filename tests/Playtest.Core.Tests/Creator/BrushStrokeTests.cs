using Playtest.Core.Creator;
using Playtest.Core.Layout;

namespace Playtest.Core.Tests.Creator;

public sealed class BrushStrokeTests
{
    [Fact]
    public void A_stroke_stays_on_the_same_part_of_the_picture()
    {
        var stroke = BrushStroke.Over(new RectMm(-10, 5, 80, 40), [10, 15, 30, 25], 4, isErasing: true);
        Assert.Equal(new BrushStroke("0.25 0.25 0.5 0.5", .05, true), stroke);
        Assert.Equal([(25, 25), (50, 50)], stroke.PointsOn(new RectMm(0, 0, 100, 100)));
        Assert.Equal(5, stroke.WidthOn(new RectMm(0, 0, 100, 100)));
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("0.1", 0)]
    [InlineData("x 0.1 NaN 0.2 1e300 0.1 0.5 0.5", 1)]
    public void Nonsense_in_a_file_is_left_out(string? points, int left)
    {
        var stroke = new BrushStroke(points!, double.NaN);
        Assert.Equal(left, stroke.PointsOn(new RectMm(0, 0, 1, 1)).Count);
        Assert.Equal(0, stroke.WidthOn(new RectMm(0, 0, 1, 1)));
    }
}

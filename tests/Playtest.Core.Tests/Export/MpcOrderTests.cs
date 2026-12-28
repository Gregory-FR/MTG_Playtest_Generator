using System.Globalization;
using Playtest.Core.Export;

namespace Playtest.Core.Tests.Export;

public class MpcOrderTests
{
    [Theory]
    [InlineData(300, 819, 1114)]
    [InlineData(800, 2184, 2972)]
    public void Pictures_include_an_eighth_of_an_inch_of_bleed(int dpi, int width, int height) =>
        Assert.Equal((width, height), MpcOrder.PixelSize(dpi));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(612, 1)]
    [InlineData(613, 2)]
    [InlineData(1225, 3)]
    public void Large_projects_need_more_orders(int cards, int orders) =>
        Assert.Equal(orders, MpcOrder.OrdersNeeded(cards));

    [Fact]
    public void The_checklist_gives_the_count_the_steps_and_what_to_check()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var text = MpcOrder.Checklist("Deck", 1000, 800, [new("Forest", 4, MpcProblemKind.NoArt)], part: 2, parts: 3);

            Assert.Contains("Part 2 of 3", text);
            Assert.Contains("enter 1000 as the exact number", text);
            Assert.Contains("2184 x 2972 pixels at 800 DPI", text);
            Assert.Contains("\"Different images\"", text);
            Assert.Contains("\"Same image\"", text);
            Assert.Contains("- 4 x Forest: no art chosen", text);
            Assert.Contains("S30", text);
            Assert.Contains("isn't supplied", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_clean_single_order_says_nothing_about_parts_or_problems()
    {
        var text = MpcOrder.Checklist("Deck", 60, 800, []);
        Assert.DoesNotContain("Part ", text);
        Assert.Contains("Every card had its full-size art", text);
    }
}

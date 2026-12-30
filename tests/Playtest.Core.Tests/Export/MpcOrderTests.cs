using System.Globalization;
using Playtest.Core.Export;

namespace Playtest.Core.Tests.Export;

public class MpcOrderTests
{
    [Fact]
    public void Pictures_include_an_eighth_of_an_inch_of_bleed() => Assert.Equal((2184, 2972), MpcOrder.PixelSize);

    [Theory]
    [InlineData(1, 18)]
    [InlineData(18, 18)]
    [InlineData(19, 36)]
    [InlineData(100, 108)]
    [InlineData(235, 396)]
    [InlineData(612, 612)]
    public void The_smallest_deck_size_that_fits_is_named(int cards, int size)
    {
        Assert.Equal(size, MpcOrder.DeckSizeFor(cards));
        Assert.Contains(MpcOrder.Steps(cards), s => s.Contains($"\"Up to {size} cards\""));
        Assert.Contains(MpcOrder.Steps(cards), s => s.Contains($"Type in {cards} as"));
    }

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
            var text = MpcOrder.Checklist("Deck", 600, [new("Forest", 4, MpcProblemKind.NoArt)], part: 2, parts: 3);

            Assert.Contains("Part 2 of 3", text);
            Assert.Contains("Type in 600 as the number", text);
            Assert.Contains("2184 x 2972 pixels at 800 DPI", text);
            Assert.Contains("\"Different for all fronts\"", text);
            Assert.Contains("\"Same for all backs\"", text);
            Assert.Contains("- 4 x Forest: no art chosen", text);
            Assert.Contains("S33", text);
            Assert.Contains("often refuses", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_clean_single_order_says_nothing_about_parts_or_problems()
    {
        var text = MpcOrder.Checklist("Deck", 60, []);
        Assert.DoesNotContain("Part ", text);
        Assert.Contains("Every card had its full-size art", text);
    }
}

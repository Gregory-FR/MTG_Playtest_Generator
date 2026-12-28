using Playtest.Core.Layout;

namespace Playtest.Core.Tests.Layout;

public class SheetLayoutTests
{
    private static SheetLayout Make(PaperSize paper, double bleed) =>
        SheetLayout.Create(paper, new CutterProfile { BleedMm = bleed });

    // The figures agreed in the scope of work.
    [Theory]
    [InlineData("US Letter", 1, 10.45, 4.7, true)]
    [InlineData("US Letter", 1.5, 8.95, 3.2, true)]
    [InlineData("US Letter", 2, 7.45, 1.7, true)]
    [InlineData("US Letter", 3, 4.45, -1.3, false)]
    [InlineData("A4", 1, 7.5, 13.5, true)]
    [InlineData("A4", 1.5, 6, 12, true)]
    [InlineData("A4", 2, 4.5, 10.5, true)]
    [InlineData("A4", 3, 1.5, 7.5, true)]
    public void Margins_match_the_scope(string paperName, double bleed, double side, double top, bool fits)
    {
        var layout = Make(PaperSize.All.Single(p => p.Name == paperName), bleed);

        Assert.Equal(side, layout.SideMarginMm, 6);
        Assert.Equal(top, layout.TopMarginMm, 6);
        Assert.Equal(fits, layout.Fits);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.5)]
    [InlineData(3)]
    public void Every_card_is_exactly_die_sized_whatever_the_bleed(double bleed)
    {
        var layout = Make(PaperSize.A4, bleed);

        Assert.Equal(9, layout.Slots.Count);
        Assert.All(layout.Slots, s =>
        {
            Assert.Equal(63, s.Card.Width, 9);
            Assert.Equal(88, s.Card.Height, 9);
            Assert.Equal(bleed, s.Card.X - s.Bleed.X, 9);
            Assert.Equal(bleed, s.Bleed.Bottom - s.Card.Bottom, 9);
        });
    }

    [Fact]
    public void Default_strip_is_91_mm_tall_and_cards_are_66_mm_apart()
    {
        var layout = Make(PaperSize.Letter, CutterProfile.DefaultBleedMm);

        Assert.Equal(91, layout.PitchYMm);
        Assert.Equal(66, layout.PitchXMm);
        Assert.Equal(3, layout.Slots[1].Card.X - layout.Slots[0].Card.Right, 9);
    }

    [Fact]
    public void Neighbouring_bleeds_touch_so_no_white_shows()
    {
        var slots = Make(PaperSize.A4, 1.5).Slots;

        Assert.Equal(slots[0].Bleed.Right, slots[1].Bleed.X, 9);
        Assert.Equal(slots[0].Bleed.Bottom, slots[3].Bleed.Y, 9);
    }

    [Fact]
    public void Four_guillotine_cuts_land_on_the_strip_edges()
    {
        var layout = Make(PaperSize.A4, 1.5);

        Assert.Equal([12d, 103, 194, 285], layout.GuillotineCutsYMm.Select(y => Math.Round(y, 6)));
        Assert.Equal(layout.Block.Bottom, layout.GuillotineCutsYMm[^1], 9);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(9, 1)]
    [InlineData(10, 2)]
    [InlineData(100, 12)]
    public void Sheets_needed(int cards, int sheets) => Assert.Equal(sheets, SheetLayout.SheetsNeeded(cards));

    [Theory]
    [InlineData(-1)]
    [InlineData(5.1)]
    [InlineData(double.NaN)]
    public void Unusable_bleed_is_refused(double bleed) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Make(PaperSize.A4, bleed));
}

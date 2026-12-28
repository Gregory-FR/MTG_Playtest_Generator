using Playtest.Core.Layout;

namespace Playtest.Core.Tests.Layout;

public class PrinterCorrectionTests
{
    [Fact]
    public void A_card_prints_at_true_size_on_a_printer_that_shrinks()
    {
        // This printer turns 150 mm into 148.5 mm across, and 200 mm into 201 mm down.
        var correction = PrinterCorrection.FromMeasurement(150, 148.5, 200, 201);
        var layout = SheetLayout.Create(PaperSize.A4, new CutterProfile { Correction = correction });
        var card = layout.Slots[0].Card;

        var (left, top) = layout.ToPrinter(card.X, card.Y);
        var (right, bottom) = layout.ToPrinter(card.Right, card.Bottom);

        Assert.Equal(63, (right - left) * (148.5 / 150), 6);
        Assert.Equal(88, (bottom - top) * (201.0 / 200), 6);
    }

    [Theory]
    [InlineData(140)] // printed with "Fit to page"
    [InlineData(0)]
    [InlineData(-150)]
    public void Implausible_measurements_are_refused(double measured) =>
        Assert.Throws<ArgumentException>(() => PrinterCorrection.FromMeasurement(150, measured, 200, 200));

    [Fact]
    public void Enlarging_the_page_can_stop_the_block_fitting()
    {
        var profile = new CutterProfile { Correction = new PrinterCorrection(1, 1.04) };

        Assert.False(SheetLayout.Create(PaperSize.Letter, profile).Fits);
        Assert.True(SheetLayout.Create(PaperSize.A4, profile).Fits);
    }
}

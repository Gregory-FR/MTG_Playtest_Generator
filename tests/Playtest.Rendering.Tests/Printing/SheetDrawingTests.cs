using Playtest.Core.Layout;
using Playtest.Rendering.Printing;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Printing;

/// <summary>Draws pages at 20 pixels per mm and measures them. The PDF is drawn by the same code.</summary>
public class SheetDrawingTests
{
    private const int Scale = 20;

    private static readonly CutterProfile NoMarks = CutterProfile.Default with { PrintGuillotineMarks = false };

    private static SKImage Solid(SKColor colour)
    {
        using var bitmap = new SKBitmap(66, 91);
        bitmap.Erase(colour);
        return SKImage.FromBitmap(bitmap);
    }

    private static SKBitmap Draw(PaperSize paper, Action<SKCanvas> draw)
    {
        var bitmap = new SKBitmap((int)(paper.WidthMm * Scale), (int)(paper.HeightMm * Scale));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.Scale(Scale);
        draw(canvas);
        return bitmap;
    }

    private static SKColor At(SKBitmap page, double xMm, double yMm) => page.GetPixel((int)(xMm * Scale), (int)(yMm * Scale));

    private static bool IsDark(SKBitmap page, double xMm, double yMm) => At(page, xMm, yMm).Red < 140;

    private static SKBitmap DrawOne(CutterProfile cutter, int slot, bool back = false)
    {
        using var red = Solid(SKColors.Red);
        var layout = SheetLayout.Create(PaperSize.Letter, cutter);
        var pictures = new Dictionary<int, SKImage> { [slot] = red };
        return Draw(PaperSize.Letter, c =>
        {
            if (back) SheetDrawing.DrawBacks(c, layout, pictures);
            else SheetDrawing.DrawFronts(c, layout, pictures);
        });
    }

    /// <summary>The red area in mm.</summary>
    private static (double Left, double Top, double Right, double Bottom) Red(SKBitmap page)
    {
        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        for (var y = 0; y < page.Height; y++)
        {
            for (var x = 0; x < page.Width; x++)
            {
                if (page.GetPixel(x, y) is not { Red: > 200, Green: < 60 }) continue;
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            }
        }
        return ((double)left / Scale, (double)top / Scale, (double)right / Scale, (double)bottom / Scale);
    }

    private static void AssertArea((double, double, double, double) expected, (double, double, double, double) actual)
    {
        const double tolerance = .11; // two pixels
        Assert.Equal(expected.Item1, actual.Item1, tolerance);
        Assert.Equal(expected.Item2, actual.Item2, tolerance);
        Assert.Equal(expected.Item3, actual.Item3, tolerance);
        Assert.Equal(expected.Item4, actual.Item4, tolerance);
    }

    [Fact]
    public void A_card_fills_its_place_and_bleed_exactly()
    {
        // US Letter: (215.9 - 3 x 66) / 2 = 8.95 across, (279.4 - 3 x 91) / 2 = 3.2 down.
        using var page = DrawOne(NoMarks, slot: 5);
        AssertArea((8.95 + 132, 3.2 + 91, 8.95 + 198, 3.2 + 182), Red(page));
    }

    [Fact]
    public void Printer_correction_scales_cards_about_the_middle_of_the_page()
    {
        using var page = DrawOne(NoMarks with { Correction = new PrinterCorrection(1.01, .98) }, slot: 0);
        AssertArea((107.95 - 99 * 1.01, 139.7 - 136.5 * .98, 107.95 - 33 * 1.01, 139.7 - 45.5 * .98), Red(page));
    }

    [Theory]
    [InlineData(0, 2, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(3, 2, 1)]
    [InlineData(8, 0, 2)]
    public void A_back_lands_behind_its_own_front(int slot, int column, int row)
    {
        using var page = DrawOne(NoMarks, slot, back: true);
        AssertArea((8.95 + column * 66, 3.2 + row * 91, 8.95 + column * 66 + 66, 3.2 + row * 91 + 91), Red(page));
    }

    [Fact]
    public void Backs_can_be_moved_right_and_down()
    {
        using var page = DrawOne(NoMarks with { BackOffsetXMm = 2, BackOffsetYMm = -1.5 }, 4, back: true);
        AssertArea((8.95 + 66 + 2, 3.2 + 91 - 1.5, 8.95 + 132 + 2, 3.2 + 182 - 1.5), Red(page));
    }

    [Fact]
    public void Guillotine_marks_stay_in_the_side_margins()
    {
        using var page = DrawOne(CutterProfile.Default, slot: 0);
        foreach (var cut in new[] { 3.2, 94.2, 185.2, 276.2 })
        {
            Assert.True(IsDark(page, 4, cut));
            Assert.True(IsDark(page, 211.9, cut));
            Assert.False(IsDark(page, 8.5, cut)); // clear of the cards
        }
        Assert.False(IsDark(page, 100, 185.2));
        Assert.False(IsDark(page, 4, 50));
    }

    [Fact]
    public void Centre_marks_and_corners_are_drawn_only_when_asked()
    {
        var both = NoMarks with { PrintCentreMarks = true, PrintDieCorners = true };
        using var marked = DrawOne(both, slot: 0);
        using var plain = DrawOne(NoMarks, slot: 0);

        // First card: cut from 10.45 to 73.45 across, starting 4.7 down.
        Assert.True(IsDark(marked, 41.95, 4));
        Assert.False(IsDark(marked, 41.95, 6)); // never on the card itself
        Assert.False(IsDark(plain, 41.95, 4));
        Assert.InRange(At(marked, 13, 4.7).Green, 150, 255);
        Assert.InRange(At(marked, 10.45, 8).Green, 150, 255);
        Assert.InRange(At(plain, 13, 4.7).Green, 0, 60);
    }

    [Theory]
    [InlineData(215.9, 279.4)]
    [InlineData(210, 297)]
    public void The_test_sheet_has_true_rulers_and_a_card_outline(double width, double height)
    {
        using var page = Draw(new PaperSize("Paper", width, height), c => SheetDrawing.DrawTestSheet(c, new PaperSize("Paper", width, height)));

        var left = (width - 150) / 2;
        Assert.True(IsDark(page, left, 24));
        Assert.True(IsDark(page, left + 150, 24));
        Assert.False(IsDark(page, left - .5, 24));
        Assert.False(IsDark(page, left + 150.5, 24));

        var top = (height - 200) / 2 + 6;
        Assert.True(IsDark(page, 20, top));
        Assert.True(IsDark(page, 20, top + 200));
        Assert.False(IsDark(page, 20, top + 200.5));

        Assert.True(IsDark(page, (width - 63) / 2, height / 2 + 30));
        Assert.True(IsDark(page, (width + 63) / 2, height / 2 + 30));
        Assert.True(IsDark(page, width / 2 + 20, (height - 88) / 2));
        Assert.True(IsDark(page, width / 2 + 20, (height + 88) / 2));
    }
}

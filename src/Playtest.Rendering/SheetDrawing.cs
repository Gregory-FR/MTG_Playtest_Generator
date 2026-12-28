using System.Globalization;
using Playtest.Core.Layout;
using Playtest.Core.Printing;
using SkiaSharp;

namespace Playtest.Rendering;

/// <summary>Draws whole pages. One unit is a millimetre, so the same code works for a PDF and for a test picture.</summary>
internal static class SheetDrawing
{
    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private const float MarkWidthMm = .25f;
    private const double MarkGapMm = 1;
    private const double CornerLengthMm = 5;

    /// <param name="pictures">Card pictures with bleed, by position. Positions left out stay blank.</param>
    public static void DrawFronts(SKCanvas canvas, SheetLayout layout, IReadOnlyDictionary<int, SKImage> pictures)
    {
        foreach (var (slot, picture) in pictures)
            canvas.DrawImage(picture, OnPaper(layout, layout.Slots[slot].Bleed), Smooth);

        if (layout.Profile.PrintGuillotineMarks) DrawGuillotineMarks(canvas, layout);
        if (layout.Profile.PrintCentreMarks) DrawCentreMarks(canvas, layout);
        if (layout.Profile.PrintDieCorners) DrawDieCorners(canvas, layout);
    }

    /// <summary>Turning the page over swaps left and right, so the left-hand card's back goes on the right.</summary>
    public static void DrawBacks(SKCanvas canvas, SheetLayout layout, IReadOnlyDictionary<int, SKImage> pictures)
    {
        foreach (var (slot, picture) in pictures)
        {
            var (row, column) = (slot / SheetLayout.Columns, slot % SheetLayout.Columns);
            var behind = layout.Slots[row * SheetLayout.Columns + (SheetLayout.Columns - 1 - column)];
            var place = OnPaper(layout, behind.Bleed);
            place.Offset((float)layout.Profile.BackOffsetXMm, (float)layout.Profile.BackOffsetYMm);
            canvas.DrawImage(picture, place, Smooth);
        }
    }

    public static void DrawTestSheet(SKCanvas canvas, PaperSize paper)
    {
        using var line = Line(SKColors.Black, .2f);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var small = new SKFont(SKTypeface.Default, 3) { Subpixel = true };
        using var large = new SKFont(SKTypeface.Default, 5) { Subpixel = true };

        var left = (float)(paper.WidthMm - TestSheet.AcrossMm) / 2;
        const float acrossY = 22, downX = 18;
        var top = (float)(paper.HeightMm - TestSheet.DownMm) / 2 + 6;
        var (right, bottom) = (left + (float)TestSheet.AcrossMm, top + (float)TestSheet.DownMm);

        canvas.DrawText("Printer test sheet", left, 12, SKTextAlign.Left, large, ink);
        canvas.DrawText("Print this page at Actual size (100%), not Fit to page.", left, 17, SKTextAlign.Left, small, ink);

        canvas.DrawLine(left, acrossY, right, acrossY, line);
        for (var mm = 0; mm <= TestSheet.AcrossMm; mm++)
        {
            canvas.DrawLine(left + mm, acrossY, left + mm, acrossY + TickLength(mm), line);
            if (mm % 10 == 0) canvas.DrawText(Number(mm), left + mm, acrossY + 8, SKTextAlign.Center, small, ink);
        }

        canvas.DrawLine(downX, top, downX, bottom, line);
        for (var mm = 0; mm <= TestSheet.DownMm; mm++)
        {
            canvas.DrawLine(downX, top + mm, downX + TickLength(mm), top + mm, line);
            if (mm % 10 == 0) canvas.DrawText(Number(mm), downX + 6, top + mm + 1, SKTextAlign.Left, small, ink);
        }

        var card = CardOutline(paper);
        canvas.DrawRect(card, line);
        string[] notes =
        [
            "One card, 63 × 88 mm", "",
            "1. Measure the ruler across the top", $"from 0 to {Number(TestSheet.AcrossMm)}.",
            "2. Measure the ruler down the side", $"from 0 to {Number(TestSheet.DownMm)}.",
            "3. Type both lengths into the app.",
        ];
        for (var i = 0; i < notes.Length; i++)
            canvas.DrawText(notes[i], card.MidX, card.Top + 25 + i * 6, SKTextAlign.Center, small, ink);
    }

    internal static SKRect CardOutline(PaperSize paper)
    {
        var card = CardFormat.Standard;
        return SKRect.Create(
            (float)(paper.WidthMm - card.WidthMm) / 2, (float)(paper.HeightMm - card.HeightMm) / 2, (float)card.WidthMm, (float)card.HeightMm);
    }

    private static void DrawGuillotineMarks(SKCanvas canvas, SheetLayout layout)
    {
        var length = layout.SideMarginMm - MarkGapMm;
        if (length <= 0) return;
        using var line = Line(SKColors.Black, MarkWidthMm);
        foreach (var y in layout.GuillotineCutsYMm)
        {
            DrawLine(canvas, layout, 0, y, length, y, line);
            DrawLine(canvas, layout, layout.Paper.WidthMm - length, y, layout.Paper.WidthMm, y, line);
        }
    }

    private static void DrawCentreMarks(SKCanvas canvas, SheetLayout layout)
    {
        // White edges keep the mark visible on a black card border.
        using var edge = Line(SKColors.White, 3 * MarkWidthMm);
        using var line = Line(SKColors.Black, MarkWidthMm);
        foreach (var paint in new[] { edge, line })
        {
            foreach (var (_, _, _, card, bleed) in layout.Slots)
            {
                DrawLine(canvas, layout, card.CentreX, bleed.Y, card.CentreX, card.Y, paint);
                DrawLine(canvas, layout, card.CentreX, card.Bottom, card.CentreX, bleed.Bottom, paint);
            }
        }
    }

    private static void DrawDieCorners(SKCanvas canvas, SheetLayout layout)
    {
        using var line = Line(new SKColor(0x1F, 0xBF, 0x4A), .5f);
        foreach (var slot in layout.Slots)
        {
            var c = slot.Card;
            foreach (var (x, inwardX) in new[] { (c.X, CornerLengthMm), (c.Right, -CornerLengthMm) })
            {
                foreach (var (y, inwardY) in new[] { (c.Y, CornerLengthMm), (c.Bottom, -CornerLengthMm) })
                {
                    DrawLine(canvas, layout, x, y, x + inwardX, y, line);
                    DrawLine(canvas, layout, x, y, x, y + inwardY, line);
                }
            }
        }
    }

    private static SKPaint Line(SKColor colour, float width) =>
        new() { Color = colour, StrokeWidth = width, Style = SKPaintStyle.Stroke, IsAntialias = true };

    private static void DrawLine(SKCanvas canvas, SheetLayout layout, double x1, double y1, double x2, double y2, SKPaint paint)
    {
        var (from, to) = (layout.ToPrinter(x1, y1), layout.ToPrinter(x2, y2));
        canvas.DrawLine((float)from.X, (float)from.Y, (float)to.X, (float)to.Y, paint);
    }

    private static SKRect OnPaper(SheetLayout layout, RectMm area)
    {
        var (from, to) = (layout.ToPrinter(area.X, area.Y), layout.ToPrinter(area.Right, area.Bottom));
        return new SKRect((float)from.X, (float)from.Y, (float)to.X, (float)to.Y);
    }

    private static float TickLength(int mm) => mm % 10 == 0 ? 5 : mm % 5 == 0 ? 3.5f : 2;

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
}

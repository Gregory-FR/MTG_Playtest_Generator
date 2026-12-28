using Playtest.Core.Creator;
using Playtest.Core.Layout;
using Playtest.Rendering.Creator;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

public class TextTests
{
    private static readonly RectMm Box = new(5, 50, 50, 25);

    private static TextBlock Fit(string text, RectMm? box = null, double max = 3) =>
        TextBlock.Fit([new TextRow(null, text.Split('\n'))], box ?? Box, max, 1.6);

    private static string[] Lines(TextBlock block) =>
        [.. block.Pieces.GroupBy(p => p.Baseline).Select(line => string.Concat(line.Select(p => p.Piece.Text + "|")))];

    [Fact]
    public void Lines_break_between_words_and_stay_inside_the_box()
    {
        var text = "Whenever this creature attacks, you may pay two mana. If you do, draw a card and lose one life.";
        var block = Fit(text);

        Assert.Equal(text.Split(' '), block.Pieces.Select(p => p.Piece.Text));
        Assert.True(Lines(block).Length > 1);
        Assert.All(block.Pieces, p => Assert.InRange(p.X + p.Piece.Width, Box.X, Box.Right + .001));
        Assert.All(block.Pieces, p => Assert.InRange(p.Baseline, Box.Y + block.Size * .5, Box.Bottom));
        Assert.Equal(3, block.Size);
    }

    [Fact]
    public void A_symbol_stays_with_the_punctuation_after_it()
    {
        // Try many widths: a colon must never start a line.
        for (var width = 8.0; width < 40; width += .7)
        {
            var block = Fit("Pay {1}{W/U}: Add {G}, or {T}: Rest.", new RectMm(0, 0, width, 80));
            foreach (var line in block.Pieces.GroupBy(p => p.Baseline))
                Assert.False(line.First().Piece.Text is ":" or ",");
        }
        Assert.Equal(["1", "W/U", "G", "T"], Fit("Pay {1}{W/U}: Add {G}, or {T}: Rest.").Pieces.Where(p => p.Piece.IsSymbol).Select(p => p.Piece.Text));
    }

    [Fact]
    public void Reminder_text_is_italic_from_bracket_to_bracket()
    {
        var pieces = Fit("Trample (It hits {T} hard.) Haste").Pieces.Where(p => !p.Piece.IsSymbol).ToArray();
        Assert.Equal(["(It", "hits", "hard.)"], pieces.Where(p => p.Piece.IsItalic).Select(p => p.Piece.Text));
        Assert.Equal(["Trample", "Haste"], pieces.Where(p => !p.Piece.IsItalic).Select(p => p.Piece.Text));
    }

    [Fact]
    public void Paragraphs_have_a_gap_between_them()
    {
        var baselines = Fit("One\nTwo").Pieces.Select(p => p.Baseline).ToArray();
        var wrapped = Fit("Oneoneone Twotwotwo", new RectMm(0, 0, 15, 30)).Pieces.Select(p => p.Baseline).ToArray();
        Assert.True(baselines[1] - baselines[0] > (wrapped[1] - wrapped[0]) * 1.2);
    }

    [Fact]
    public void A_word_wider_than_the_box_is_broken_up()
    {
        var word = new string('W', 80);
        var block = Fit(word);
        Assert.Equal(word, string.Concat(block.Pieces.Select(p => p.Piece.Text)));
        Assert.All(block.Pieces, p => Assert.True(p.X + p.Piece.Width <= Box.Right + .001));
    }

    [Fact]
    public void Planeswalker_abilities_get_a_row_each()
    {
        var rows = TextRows.For(new CustomFace { RulesText = "Static text.\n+1: Draw.\n[-X]: Lose.\nMore of it.\n0: Rest.\n10 cards: no.", FlavorText = "Hm." }, BadgeKind.Loyalty);

        Assert.Equal([null, "+1", "−X", null, "0", null, null], rows.Select(r => r.Badge));
        Assert.Equal(["Draw."], rows[1].Paragraphs);
        Assert.True(rows[^1].IsFlavor);
    }

    [Fact]
    public void Saga_chapters_get_a_row_each_and_plain_text_is_left_alone()
    {
        const string text = "(Add a lore counter.)\nI, II — Draw a card.\nIII — Win.";
        Assert.Equal([null, "I, II", "III"], TextRows.For(new CustomFace { RulesText = text }, BadgeKind.Chapter).Select(r => r.Badge));

        var plain = Assert.Single(TextRows.For(new CustomFace { RulesText = text }, BadgeKind.None));
        Assert.Equal(3, plain.Paragraphs.Count);
    }

    [Fact]
    public void Every_kind_of_symbol_has_its_own_look_inside_its_own_space()
    {
        string[] codes = ["W", "U", "B", "R", "G", "C", "S", "E", "P", "X", "Y", "Z", "0", "1", "2", "10", "15", "100", "1000000", "½", "∞", "T", "Q",
            "W/U", "U/W", "B/G", "2/W", "C/R", "G/P", "R/P", "G/U/P", "CHAOS", "A", "TK"];
        var seen = new HashSet<string>();
        foreach (var code in codes)
        {
            using var bitmap = new SKBitmap(200, 100);
            bitmap.Erase(SKColors.Transparent);
            using (var canvas = new SKCanvas(bitmap))
                ManaSymbols.Draw(canvas, code, 10, 50, 40);

            var right = 10 + ManaSymbols.Width(code) * 40;
            for (var y = 0; y < 100; y++)
                for (var x = 0; x < 200; x++)
                    if (bitmap.GetPixel(x, y).Alpha > 8)
                        Assert.True(x >= 9 && x <= right + 1 && y is >= 29 and <= 71, $"{code} at {x}, {y}");
            Assert.True(seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bitmap.GetPixelSpan()))), $"{code} looks like another symbol");
        }
        Assert.True(ManaSymbols.IsKnown("G/U/P"));
        Assert.False(ManaSymbols.IsKnown("CHAOS"));
    }
}

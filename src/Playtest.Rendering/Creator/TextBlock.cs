using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>One row of a text box: a loyalty ability, a saga chapter, or simply all of the text.</summary>
/// <param name="Badge">Shown to the left, such as +1 or II.</param>
internal sealed record TextRow(string? Badge, IReadOnlyList<string> Paragraphs)
{
    public bool IsFlavor { get; init; }
}

/// <summary>Text with symbols in it, wrapped on words and sized to fit a box.</summary>
internal sealed class TextBlock
{
    private const double SymbolGap = .07;

    /// <summary>A piece of a word: text, or a symbol's code.</summary>
    internal readonly record struct Piece(string Text, bool IsSymbol, bool IsItalic, double Width);
    internal readonly record struct PlacedPiece(Piece Piece, double X, double Baseline);
    internal sealed record PlacedRow(TextRow Row, RectMm Area);

    private Lettering Letters { get; init; } = Lettering.Own;
    private readonly List<PlacedPiece> _pieces = [];
    private readonly List<PlacedRow> _rows = [];

    public double Size { get; private init; }

    /// <summary>False when even the smallest size overflows the box.</summary>
    public bool Fits { get; private set; }

    /// <summary>Everything drawn, for keeping text inside the safe area.</summary>
    public RectMm Bounds { get; private set; }

    public IReadOnlyList<PlacedRow> Rows => _rows;
    internal IReadOnlyList<PlacedPiece> Pieces => _pieces;

    /// <summary>The height the text needs when nothing makes it shrink.</summary>
    public static double HeightAt(double size, IReadOnlyList<TextRow> rows, double width, double badgeWidth, double rowGap, Lettering? letters = null)
    {
        var block = new TextBlock { Size = size, Letters = letters ?? Lettering.Own };
        return rows.Sum(r => block.RowHeight(r, width - (r.Badge is null ? 0 : badgeWidth))) + rowGap * Math.Max(0, rows.Count - 1);
    }

    /// <summary>The largest text, between the two sizes, that fits.</summary>
    public static TextBlock Fit(IReadOnlyList<TextRow> rows, RectMm box, double maxSize, double minSize, double badgeWidth = 0, double rowGap = 0, Lettering? letters = null)
    {
        var size = maxSize;
        while (size > minSize && HeightAt(size, rows, box.Width, badgeWidth, rowGap, letters) > box.Height)
            size = Math.Max(minSize, size - .05);

        var block = new TextBlock { Size = size, Letters = letters ?? Lettering.Own };
        var needed = HeightAt(size, rows, box.Width, badgeWidth, rowGap, letters);
        block.Fits = needed <= box.Height + .01;

        // Rows with badges share spare space between them. Plain text sits in the middle.
        var spare = Math.Max(0, box.Height - needed);
        var hasBadges = rows.Any(r => r.Badge is not null);
        var each = hasBadges ? spare / rows.Count : 0;
        var y = box.Y + (hasBadges ? 0 : spare / 2);
        foreach (var row in rows)
        {
            var indent = row.Badge is null ? 0 : badgeWidth;
            var height = block.RowHeight(row, box.Width - indent);
            block.Place(row, box.X + indent, y + (height + each - block.Measure(row, box.Width - indent)) / 2, box.Width - indent);
            block._rows.Add(new PlacedRow(row, new RectMm(box.X, y, box.Width, height + each)));
            y += height + each + rowGap;
        }
        block.Bounds = new RectMm(box.X, box.Y + (hasBadges ? 0 : spare / 2), box.Width, needed + (hasBadges ? spare : 0));
        return block;
    }

    public void Draw(SKCanvas canvas, SKColor ink)
    {
        foreach (var (piece, x, baseline) in _pieces)
        {
            if (piece.IsSymbol)
                ManaSymbols.Draw(canvas, piece.Text, x + SymbolGap * Size / 2, baseline - Size * .32, Size * Letters.SymbolSize, Letters.Symbols);
            else
                Pen.Text(canvas, piece.IsItalic ? Letters.Italic : Letters.Rules, piece.Text, x, baseline, Size, ink);
        }
    }

    /// <summary>Lines of flavour text, such as a quote and who said it, stay together.</summary>
    private double Gap(TextRow row) => row.IsFlavor ? 0 : Letters.ParagraphGap * Size;

    private double RowHeight(TextRow row, double width) => Math.Max(Measure(row, width), row.Badge is null ? 0 : Letters.BadgeHeight);

    /// <summary>True if any of the text runs into this area.</summary>
    public bool Touches(RectMm area) => _pieces.Any(p =>
        p.X < area.Right && p.X + p.Piece.Width > area.X && p.Baseline > area.Y && p.Baseline - Size * .7 < area.Bottom);

    private double Measure(TextRow row, double width)
    {
        var height = 0.0;
        foreach (var paragraph in row.Paragraphs)
            height += (height > 0 ? Gap(row) : 0) + Wrap(paragraph, row.IsFlavor, width).Count * Letters.LineHeight * Size;
        return height;
    }

    private void Place(TextRow row, double x, double y, double width)
    {
        foreach (var paragraph in row.Paragraphs)
        {
            foreach (var line in Wrap(paragraph, row.IsFlavor, width))
            {
                var at = x;
                foreach (var (word, space) in line)
                {
                    at += space;
                    foreach (var piece in word)
                    {
                        _pieces.Add(new PlacedPiece(piece, at, y + Size * .87));
                        at += piece.Width;
                    }
                }
                y += Letters.LineHeight * Size;
            }
            y += Gap(row);
        }
    }

    /// <summary>Lines of words, each with the space before it.</summary>
    private List<List<(List<Piece> Word, double Space)>> Wrap(string paragraph, bool isFlavor, double width)
    {
        var space = Pen.Measure(Letters.Rules, "n n", Size) - Pen.Measure(Letters.Rules, "nn", Size);
        var lines = new List<List<(List<Piece>, double)>> { new() };
        var used = 0.0;
        foreach (var word in Words(paragraph, isFlavor).SelectMany(w => BreakIfTooLong(w, width)))
        {
            var length = word.Sum(p => p.Width);
            var before = lines[^1].Count == 0 ? 0 : space;
            if (before > 0 && used + before + length > width)
            {
                lines.Add([]);
                (used, before) = (0, 0);
            }
            lines[^1].Add((word, before));
            used += before + length;
        }
        return lines;
    }

    private IEnumerable<List<Piece>> Words(string paragraph, bool isFlavor)
    {
        var word = new List<Piece>();
        var start = 0;
        var isReminder = false;
        for (var i = 0; i <= paragraph.Length; i++)
        {
            var symbol = ManaText.SymbolAt(paragraph, i);
            var isSpace = i == paragraph.Length || char.IsWhiteSpace(paragraph[i]);
            var opens = !isSpace && paragraph[i] == '(';
            if (symbol is null && !isSpace && !opens)
            {
                if (paragraph[i] != ')' || !isReminder) continue;
                Finish(i + 1);
                isReminder = false;
                continue;
            }

            Finish(i);
            if (symbol is { } found)
            {
                word.Add(new Piece(found.Code, true, false, (ManaSymbols.Width(found.Code) * Letters.SymbolSize + SymbolGap) * Size));
                start = found.Next;
                i = found.Next - 1;
            }
            else if (opens)
            {
                isReminder = true;
            }
            else
            {
                if (word.Count > 0) yield return word;
                word = [];
                start = i + 1;
            }
        }

        void Finish(int end)
        {
            if (end > start)
                word.Add(TextPiece(paragraph[start..end], isFlavor || isReminder));
            start = end;
        }
    }

    private Piece TextPiece(string text, bool isItalic) =>
        new(text, false, isItalic, Pen.Measure(isItalic ? Letters.Italic : Letters.Rules, text, Size));

    /// <summary>A single word wider than the box, or text in a language without spaces, breaks between characters.</summary>
    private IEnumerable<List<Piece>> BreakIfTooLong(List<Piece> word, double width)
    {
        if (word.Sum(p => p.Width) <= width)
        {
            yield return word;
            yield break;
        }

        var part = new List<Piece>();
        var used = 0.0;
        foreach (var piece in word)
        {
            IEnumerable<string> characters = piece.IsSymbol ? [piece.Text] : System.Globalization.StringInfo.GetTextElementEnumerator(piece.Text).AsStrings();
            foreach (var character in characters)
            {
                var next = piece.IsSymbol ? piece : TextPiece(character, piece.IsItalic);
                if (part.Count > 0 && used + next.Width > width)
                {
                    yield return part;
                    (part, used) = ([], 0);
                }
                part.Add(next);
                used += next.Width;
            }
        }
        if (part.Count > 0) yield return part;
    }
}

file static class TextElements
{
    public static IEnumerable<string> AsStrings(this System.Globalization.TextElementEnumerator elements)
    {
        while (elements.MoveNext())
            yield return elements.GetTextElement();
    }
}

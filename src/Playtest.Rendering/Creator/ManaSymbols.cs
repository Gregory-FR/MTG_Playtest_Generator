using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>
/// Our own simple symbols: a coloured disc with a letter or number, and plain shapes for
/// tapping and untapping. These are not Wizards' artwork.
/// </summary>
internal static class ManaSymbols
{
    private static readonly SKColor Ink = new(0x1B, 0x1B, 0x1F);
    private static readonly SKColor Grey = new(0xCF, 0xCC, 0xC8);

    private static readonly Dictionary<string, SKColor> Discs = new()
    {
        ["W"] = new(0xF8, 0xF0, 0xC8),
        ["U"] = new(0x9A, 0xCE, 0xF0),
        ["B"] = new(0xB4, 0xA8, 0xB8),
        ["R"] = new(0xF2, 0x9C, 0x80),
        ["G"] = new(0x96, 0xCC, 0x9E),
        ["C"] = new(0xE4, 0xE6, 0xE8),
        ["S"] = new(0xD8, 0xF0, 0xF8),
        ["P"] = new(0x58, 0x54, 0x5C),
        ["E"] = new(0xFF, 0xD6, 0x66),
    };

    /// <summary>False for a code that is only shown as text in a box.</summary>
    public static bool IsKnown(string code) => code is "T" or "Q" || code.Split('/') is { Length: <= 3 } parts && parts.All(IsKnownPart);

    /// <summary>Width as a share of the height.</summary>
    public static double Width(string code) => IsKnown(code) ? 1 : Math.Max(1.2, .5 + .5 * code.Length);

    /// <summary>Draws a symbol of this height with its left edge at x.</summary>
    /// <param name="sheet">Real symbols, where there are any. One it lacks is drawn our way.</param>
    public static void Draw(SKCanvas canvas, string code, double x, double centreY, double size, Real.SymbolSheet? sheet = null)
    {
        if (sheet?.Draw(canvas, code, x, centreY, size) == true) return;
        var width = Width(code) * size;
        canvas.Save();
        canvas.Translate((float)(x + width / 2), (float)centreY);
        canvas.Scale((float)size); // from here on, a symbol is 1 high
        if (!IsKnown(code))
            DrawUnknown(canvas, code, width / size);
        else if (code is "T" or "Q")
            DrawTurn(canvas, isTap: code == "T");
        else if (code.Contains('/'))
            DrawSplit(canvas, code.Split('/'));
        else
            DrawDisc(canvas, code);
        canvas.Restore();
    }

    private static bool IsKnownPart(string part) =>
        Discs.ContainsKey(part) || part is "X" or "Y" or "Z" or "½" or "∞" || part.Length is > 0 and < 8 && part.All(char.IsAsciiDigit);

    private static SKColor DiscColour(string part) => Discs.GetValueOrDefault(part, Grey);

    private static void DrawDisc(SKCanvas canvas, string code)
    {
        using (var disc = Pen.Fill(DiscColour(code)))
            canvas.DrawCircle(0, 0, .5f, disc);
        Rim(canvas);
        Letter(canvas, code, 0, 0, .74, DiscColour(code));
    }

    private static void DrawSplit(SKCanvas canvas, string[] parts)
    {
        // Two halves on a slant. A third part, as in {G/U/P}, goes in the middle.
        for (var i = 0; i < 2; i++)
        {
            canvas.Save();
            canvas.RotateDegrees(-45);
            canvas.ClipRect(i == 0 ? new SKRect(-1, -1, 1, 0) : new SKRect(-1, 0, 1, 1), SKClipOperation.Intersect, true);
            using var half = Pen.Fill(DiscColour(parts[i]));
            canvas.DrawCircle(0, 0, .5f, half);
            canvas.Restore();
        }
        using (var divide = Pen.Line(Ink, .035))
            canvas.DrawLine(-.35f, .35f, .35f, -.35f, divide);
        Rim(canvas);
        var isThree = parts.Length > 2;
        var (offset, size) = isThree ? (.25, .32) : (.175, .46);
        Letter(canvas, parts[0], -offset, -offset, size, DiscColour(parts[0]));
        Letter(canvas, parts[1], offset, offset, size, DiscColour(parts[1]));
        if (!isThree) return;
        using (var middle = Pen.Fill(DiscColour(parts[2])))
            canvas.DrawCircle(0, 0, .19f, middle);
        Letter(canvas, parts[2], 0, 0, .3, DiscColour(parts[2]));
    }

    /// <summary>A square-cornered arrow turning right for tap, and left for untap.</summary>
    private static void DrawTurn(SKCanvas canvas, bool isTap)
    {
        using (var disc = Pen.Fill(isTap ? Grey : Ink))
            canvas.DrawCircle(0, 0, .5f, disc);
        Rim(canvas);
        if (!isTap)
            canvas.Scale(-1, 1);
        using var arrow = Pen.Polygon(
            (-.24, .3), (-.24, -.17), (.04, -.17), (.04, -.33), (.32, -.09), (.04, .15), (.04, -.01), (-.08, -.01), (-.08, .3));
        Pen.Shape(canvas, arrow, isTap ? Ink : Grey);
    }

    private static void DrawUnknown(SKCanvas canvas, string code, double width)
    {
        using var box = Pen.Facet(new((-width / 2) + .02, -.48, width - .04, .96), .15);
        Pen.Shape(canvas, box, Grey, Ink, .04);
        Letter(canvas, code, 0, 0, .66, Grey, width - .2);
    }

    private static void Rim(SKCanvas canvas)
    {
        using var rim = Pen.Line(Ink, .04);
        canvas.DrawCircle(0, 0, .48f, rim);
    }

    private static void Letter(SKCanvas canvas, string text, double x, double y, double size, SKColor behind, double maxWidth = .8)
    {
        var width = Pen.Measure(TextRole.Symbol, text, size);
        if (width > maxWidth)
            (size, width) = (size * maxWidth / width, maxWidth);
        var isDark = behind.Red + behind.Green + behind.Blue < 330;
        Pen.Text(canvas, TextRole.Symbol, text, x - width / 2, y + size * .345, size, isDark ? SKColors.White : Ink);
    }
}

using SkiaSharp;

namespace Playtest.Rendering.Creator;

// Sizes are in millimetres.
internal sealed record Lettering
{
    // In fonts every PC has.
    public static readonly Lettering Own = new();

    public TextRole Title { get; init; } = TextRole.Title;
    public TextRole Type { get; init; } = TextRole.Title;
    public TextRole Stats { get; init; } = TextRole.Title;
    public TextRole Rules { get; init; } = TextRole.Rules;
    public TextRole Italic { get; init; } = TextRole.RulesItalic;
    public TextRole SmallPrint { get; init; } = TextRole.SmallPrint;

    public double TitleSize { get; init; } = 3.7;
    public double TypeSize { get; init; } = 2.75;
    public double StatsSize { get; init; } = 4;
    public double CostSize { get; init; } = 3.7;

    // From the right end of the title bar to the cost.
    public double CostInset { get; init; } = 1.2;
    public bool HasCostShadow { get; init; }

    // Between the side of a box and its text.
    public double Inset { get; init; } = 1.5;

    // Above and below the rules text.
    public double TextInset { get; init; } = 1.1;
    public double BadgeWidth { get; init; } = 7;
    // The least height of a row with a badge, so the badges never touch.
    public double BadgeHeight { get; init; }
    public double RowGap { get; init; } = 1.5;

    // As shares of the text size.
    public double LineHeight { get; init; } = 1.13;
    public double ParagraphGap { get; init; } = .38;

    public double SymbolSize { get; init; } = .92;

    // For the name and type line.
    public bool HasCapitals { get; init; }

    public bool HasCurlyQuotes { get; init; }

    // Under everything but the rules text.
    public (SKColor Colour, double X, double Y)? Shadow { get; init; }
    public string ArtistBefore { get; init; } = "Art: ";
    public Real.SymbolSheet? Symbols { get; init; }
}

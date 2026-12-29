using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>The fonts, sizes and symbols of a frame. Sizes are in millimetres.</summary>
internal sealed record Lettering
{
    /// <summary>The app's own look, in fonts every PC has.</summary>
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

    /// <summary>From the right end of the title bar to the cost.</summary>
    public double CostInset { get; init; } = 1.2;
    public bool HasCostShadow { get; init; }

    /// <summary>Between the side of a box and its text.</summary>
    public double Inset { get; init; } = 1.5;

    /// <summary>Above and below the rules text.</summary>
    public double TextInset { get; init; } = 1.1;
    public double BadgeWidth { get; init; } = 7;
    /// <summary>The least room for a row with a badge, so the badges never touch.</summary>
    public double BadgeHeight { get; init; }
    public double RowGap { get; init; } = 1.5;

    /// <summary>As shares of the text size.</summary>
    public double LineHeight { get; init; } = 1.13;
    public double ParagraphGap { get; init; } = .38;

    public double SymbolSize { get; init; } = .92;

    /// <summary>The name and type line are printed in capitals.</summary>
    public bool HasCapitals { get; init; }

    /// <summary>Straight quote marks are printed as curly ones.</summary>
    public bool HasCurlyQuotes { get; init; }

    /// <summary>Under everything but the rules text.</summary>
    public (SKColor Colour, double X, double Y)? Shadow { get; init; }
    public string ArtistBefore { get; init; } = "Art: ";
    public Real.SymbolSheet? Symbols { get; init; }
}

namespace Playtest.Core.Layout;

/// <summary>Everything about how sheets are cut. Saved once and reused.</summary>
public sealed record CutterProfile
{
    public const double DefaultBleedMm = 1.5;
    public const double MaxBleedMm = 5;

    public CardFormat Card { get; init; } = CardFormat.Standard;
    public double BleedMm { get; init; } = DefaultBleedMm;

    /// <summary>Marks in the side margins showing the four straight cuts.</summary>
    public bool PrintGuillotineMarks { get; init; } = true;

    /// <summary>Small marks in the waste between cards showing each card's centre.</summary>
    public bool PrintCentreMarks { get; init; }

    /// <summary>The green corner guides. Always shown on screen, printed only when asked.</summary>
    public bool PrintDieCorners { get; init; }

    public PrinterCorrection Correction { get; init; } = PrinterCorrection.None;

    public static CutterProfile Default { get; } = new();
}

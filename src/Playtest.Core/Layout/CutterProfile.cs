namespace Playtest.Core.Layout;

public sealed record CutterProfile
{
    public const double DefaultBleedMm = 1.5;
    public const double MaxBleedMm = 5;
    public const double MaxBackOffsetMm = 10;

    public CardFormat Card { get; init; } = CardFormat.Standard;
    public double BleedMm { get; init; } = DefaultBleedMm;

    /// <summary>In the side margins, for the four straight cuts.</summary>
    public bool PrintGuillotineMarks { get; init; } = true;

    /// <summary>In the waste between cards.</summary>
    public bool PrintCentreMarks { get; init; }

    /// <summary>Always shown on screen, printed only when asked.</summary>
    public bool PrintDieCorners { get; init; }

    public PrinterCorrection Correction { get; init; } = PrinterCorrection.None;

    /// <summary>Moves the backs right and down, for a printer that lands off-centre on the second side.</summary>
    public double BackOffsetXMm { get; init; }
    public double BackOffsetYMm { get; init; }

    public static CutterProfile Default { get; } = new();
}

namespace Playtest.Core.Layout;

/// <summary>
/// Cancels out a printer that stretches or shrinks the page. A factor above 1 enlarges the
/// page sent to the printer, for a printer whose output comes out small.
/// </summary>
public sealed record PrinterCorrection(double X, double Y)
{
    public const double MaxAdjustment = 0.05;

    public static PrinterCorrection None { get; } = new(1, 1);

    /// <summary>Works out the correction from the test sheet's rulers.</summary>
    public static PrinterCorrection FromMeasurement(
        double rulerXMm, double measuredXMm, double rulerYMm, double measuredYMm) =>
        new(Factor(rulerXMm, measuredXMm), Factor(rulerYMm, measuredYMm));

    public bool IsValid => InRange(X) && InRange(Y);

    private static bool InRange(double f) => Math.Abs(f - 1) <= MaxAdjustment;

    private static double Factor(double ruler, double measured)
    {
        var factor = ruler / measured;
        if (!(ruler > 0) || !(measured > 0) || !InRange(factor))
            throw new ArgumentException(
                "That measurement is more than 5% out. Check that the sheet was printed at Actual size, then measure again.");
        return factor;
    }
}

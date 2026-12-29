namespace Playtest.Core.Layout;

/// <summary>How well a picture suits a card once printed.</summary>
/// <param name="Dpi">Dots per inch at the size it will be printed.</param>
/// <param name="IsStretched">Its shape is noticeably different from a card's.</param>
public readonly record struct PrintFit(double Dpi, bool IsStretched)
{
    public const double GoodDpi = 300;

    private const double ShapeTolerance = .03;

    // A picture made for exactly 300 comes out a hair under, because pixels are whole numbers.
    public bool IsLowQuality => Math.Round(Dpi) < GoodDpi;

    public static PrintFit Of(int width, int height, CardFormat card)
    {
        var printed = card.WithBleed(ArtGeometry.DetectBleedMm(width, height, card));
        var (across, down) = (width / printed.Width, height / printed.Height);
        return new PrintFit(
            Math.Min(across, down) * ArtGeometry.MmPerInch,
            Math.Abs(across / down - 1) > ShapeTolerance);
    }
}

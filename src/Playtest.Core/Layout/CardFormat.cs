namespace Playtest.Core.Layout;

/// <summary>The finished size of a card after die cutting, in millimetres.</summary>
public sealed record CardFormat(string Name, double WidthMm, double HeightMm, double CornerRadiusMm)
{
    public static CardFormat Standard { get; } = new("Standard card", 63, 88, 3);

    /// <summary>The card with this much bleed on every side, measured from its cut corner.</summary>
    public RectMm WithBleed(double mm) => new RectMm(0, 0, WidthMm, HeightMm).Inflate(mm);

    public (int Width, int Height) PixelSize(double bleedMm, double dpi)
    {
        var all = WithBleed(bleedMm);
        return (ArtGeometry.Pixels(all.Width, dpi), ArtGeometry.Pixels(all.Height, dpi));
    }
}

namespace Playtest.Core.Layout;

/// <summary>Works out whether card art already has bleed around it.</summary>
public static class ArtGeometry
{
    /// <summary>MakePlayingCards' bleed, an eighth of an inch, which finished card art is usually made with.</summary>
    public const double MpcBleedMm = 3.175;

    public const double MmPerInch = 25.4;

    /// <summary>Bleed makes a card slightly wider for its height, so the shape shows which it is.</summary>
    public static double DetectBleedMm(int width, int height, CardFormat card)
    {
        var shape = (double)width / height;
        var bare = card.WidthMm / card.HeightMm;
        var withBleed = (card.WidthMm + 2 * MpcBleedMm) / (card.HeightMm + 2 * MpcBleedMm);
        return Math.Abs(shape - withBleed) < Math.Abs(shape - bare) ? MpcBleedMm : 0;
    }

    public static int Pixels(double mm, double dpi) => (int)Math.Round(mm / MmPerInch * dpi);
}

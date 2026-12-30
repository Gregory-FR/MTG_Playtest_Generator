using System.Globalization;
using Playtest.Core.Layout;

namespace Playtest.Core.Creator;

/// <summary>One stroke over the art, which brings what it covers in front of the frame. In shares of the picture, so it moves and grows with it.</summary>
/// <param name="Points">Such as "0.1 0.2 0.15 0.2": across, then down.</param>
/// <param name="Width">A share of the picture's width.</param>
/// <param name="IsErasing">Puts what it covers back behind the frame.</param>
public sealed record BrushStroke(string Points, double Width, bool IsErasing = false)
{
    /// <param name="points">Across, then down, in the picture's units.</param>
    public static BrushStroke Over(RectMm picture, IReadOnlyList<double> points, double width, bool isErasing) => new(
        string.Join(' ', points.Select((p, i) => (i % 2 == 0 ? (p - picture.X) / picture.Width : (p - picture.Y) / picture.Height).ToString("0.####", CultureInfo.InvariantCulture))),
        Math.Round(width / picture.Width, 5), isErasing);

    /// <summary>Where it runs with the picture there. A hand-edited file could hold anything, so what makes no sense is left out.</summary>
    public IReadOnlyList<(double X, double Y)> PointsOn(RectMm picture)
    {
        var numbers = (Points ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && Math.Abs(n) < 100 ? n : double.NaN);
        return [.. numbers.Chunk(2).Where(p => p is [var x, var y] && double.IsFinite(x) && double.IsFinite(y))
            .Select(p => (picture.X + p[0] * picture.Width, picture.Y + p[1] * picture.Height))];
    }

    public double WidthOn(RectMm picture) => (double.IsFinite(Width) ? Math.Clamp(Width, 0, 1) : 0) * picture.Width;
}

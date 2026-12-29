using Playtest.Core.Layout;

namespace Playtest.Core.Creator;

/// <summary>
/// Which part of the art shows. Kept as shares of the picture rather than pixels, so it
/// means the same for a small preview and the full-size art.
/// </summary>
/// <param name="Zoom">1 just fills the art area. Less leaves gaps.</param>
/// <param name="X">The point across the picture, from 0 to 1, that sits in the middle of the art area.</param>
/// <param name="Y">The same, down the picture.</param>
public sealed record ArtCrop(double Zoom = 1, double X = .5, double Y = .5)
{
    public const double MinZoom = .5, MaxZoom = 5;

    public static ArtCrop Default { get; } = new();

    /// <summary>The app finds the subject and fits it to whichever frame the card has. The other numbers aren't used.</summary>
    public static ArtCrop Automatic { get; } = new() { IsAutomatic = true };

    public bool IsAutomatic { get; init; }

    /// <summary>The same place by hand, to carry on from. An automatic crop turns into this once it is changed.</summary>
    public ArtCrop ByHand(RectMm area, RectMm placed) => !IsAutomatic ? this : new(
        1 / Math.Max(area.Width / placed.Width, area.Height / placed.Height),
        (area.CentreX - placed.X) / placed.Width,
        (area.CentreY - placed.Y) / placed.Height);

    /// <summary>Where the whole picture goes, in the same units as the area. Most of it may fall outside.</summary>
    public RectMm Place(double pictureWidth, double pictureHeight, RectMm area)
    {
        var scale = Math.Max(area.Width / pictureWidth, area.Height / pictureHeight) * Limit(Zoom, MinZoom, MaxZoom, 1);
        var (width, height) = (pictureWidth * scale, pictureHeight * scale);
        return new RectMm(
            area.CentreX - Hold(X, area.Width / width) * width,
            area.CentreY - Hold(Y, area.Height / height) * height,
            width, height);
    }

    /// <summary>The crop after dragging the picture by this distance.</summary>
    public ArtCrop Drag(double dx, double dy, RectMm area, RectMm placed) => this with
    {
        X = Hold(Hold(X, area.Width / placed.Width) - dx / placed.Width, area.Width / placed.Width),
        Y = Hold(Hold(Y, area.Height / placed.Height) - dy / placed.Height, area.Height / placed.Height),
    };

    public ArtCrop ZoomBy(double factor) => this with { Zoom = Limit(Zoom * factor, MinZoom, MaxZoom, 1) };

    /// <summary>Stops a picture that covers the area being dragged off it, and a smaller one being lost outside.</summary>
    /// <param name="shown">The area's size as a share of the picture. More than 1 when the picture is smaller.</param>
    private static double Hold(double centre, double shown)
    {
        var (low, high) = (shown / 2, 1 - shown / 2);
        return Limit(centre, Math.Min(low, high), Math.Max(low, high), .5);
    }

    // A hand-edited file could hold anything, including numbers that aren't numbers.
    private static double Limit(double value, double low, double high, double otherwise) =>
        double.IsFinite(value) ? Math.Clamp(value, low, high) : otherwise;
}

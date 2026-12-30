using System.Text.Json.Serialization;
using Playtest.Core.Layout;

namespace Playtest.Core.Creator;

/// <summary>Which part of the art shows, in shares of the picture, so it means the same for a preview and the full size.</summary>
/// <param name="Zoom">1 just fills the art area. Less leaves gaps.</param>
/// <param name="X">The point across the picture, from 0 to 1, in the middle of the art area.</param>
public sealed record ArtCrop(double Zoom = 1, double X = .5, double Y = .5)
{
    public const double MinZoom = .5, MaxZoom = 5, MinFilledZoom = .25;

    public static ArtCrop Default { get; } = new();

    /// <summary>The app crops to suit the frame. The other numbers aren't used.</summary>
    public static ArtCrop Automatic { get; } = new() { IsAutomatic = true };

    public bool IsAutomatic { get; init; }

    /// <summary>The picture may be moved off the area's edges. The gap gets the colours of the picture's own edge.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FillsGaps { get; init; }

    private double LeastZoom => FillsGaps ? MinFilledZoom : MinZoom;

    /// <summary>The same place as plain numbers, ready to be changed.</summary>
    /// <param name="art">Where it is now. If null, an automatic crop stays as it is.</param>
    public ArtCrop ByHand(PlacedArt? art) => !IsAutomatic || art is not var (area, picture) ? this : new(
        1 / Math.Max(area.Width / picture.Width, area.Height / picture.Height),
        (area.CentreX - picture.X) / picture.Width,
        (area.CentreY - picture.Y) / picture.Height);

    /// <summary>The whole picture, in the area's units. Most of it may fall outside.</summary>
    public RectMm Place(double pictureWidth, double pictureHeight, RectMm area)
    {
        var scale = Math.Max(area.Width / pictureWidth, area.Height / pictureHeight) * Limit(Zoom, LeastZoom, MaxZoom, 1);
        var (width, height) = (pictureWidth * scale, pictureHeight * scale);
        return new RectMm(
            area.CentreX - Hold(X, area.Width / width) * width,
            area.CentreY - Hold(Y, area.Height / height) * height,
            width, height);
    }

    public ArtCrop Drag(double dx, double dy, PlacedArt art)
    {
        var (across, down) = (art.Area.Width / art.Picture.Width, art.Area.Height / art.Picture.Height);
        return this with
        {
            X = Hold(Hold(X, across) - dx / art.Picture.Width, across),
            Y = Hold(Hold(Y, down) - dy / art.Picture.Height, down),
        };
    }

    public ArtCrop ZoomBy(double factor) => this with { Zoom = Limit(Zoom * factor, LeastZoom, MaxZoom, 1) };

    // Keeps a large picture covering the area, and a small one from getting lost outside it.
    // shown: the area's size as a share of the picture, above 1 when the picture is smaller.
    private double Hold(double centre, double shown)
    {
        var (low, high) = (shown / 2, 1 - shown / 2);
        if (FillsGaps)
        {
            var inView = .25 * Math.Min(1, shown); // enough to take hold of again
            (low, high) = (inView - low, 1 - inView + shown / 2);
        }
        return Limit(centre, Math.Min(low, high), Math.Max(low, high), .5);
    }

    // A hand-edited file could hold anything, even NaN.
    private static double Limit(double value, double low, double high, double otherwise) =>
        double.IsFinite(value) ? Math.Clamp(value, low, high) : otherwise;
}

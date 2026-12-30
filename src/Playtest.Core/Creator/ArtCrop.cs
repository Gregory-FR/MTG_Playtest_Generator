using System.Text.Json.Serialization;
using Playtest.Core.Layout;

namespace Playtest.Core.Creator;

public enum ArtSide { Left, Top, Right, Bottom }

/// <summary>Which part of the art shows, in shares of the picture, so it means the same for a preview and the full size.</summary>
/// <param name="Zoom">1 just fills the art area. Less leaves gaps, which are filled to match the picture.</param>
/// <param name="X">The point across the picture, from 0 to 1, in the middle of the art area.</param>
public sealed record ArtCrop(double Zoom = 1, double X = .5, double Y = .5)
{
    public const double MinZoom = .1, MaxZoom = 5;
    private const double LeastKept = .05;

    public static ArtCrop Default { get; } = new();

    /// <summary>The art as it is, not zoomed. The other numbers aren't used, apart from what is cut off.</summary>
    public static ArtCrop Automatic { get; } = new() { IsAutomatic = true };

    public bool IsAutomatic { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double CutLeft { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double CutTop { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double CutRight { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double CutBottom { get; init; }

    [JsonIgnore] public bool IsCut => CutLeft > 0 || CutTop > 0 || CutRight > 0 || CutBottom > 0;

    /// <summary>Back to where the app puts it, still cut the same way.</summary>
    public ArtCrop PutBack() => Automatic with { CutLeft = CutLeft, CutTop = CutTop, CutRight = CutRight, CutBottom = CutBottom };

    /// <summary>Only the art of a picture that shows a whole card in the usual frame.</summary>
    public static ArtCrop OfWholeCard(int width, int height)
    {
        var card = CardFormat.Standard;
        var bleed = ArtGeometry.DetectBleedMm(width, height, card);
        var all = card.WithBleed(bleed);
        return Automatic with
        {
            CutLeft = (bleed + 4.9) / all.Width,
            CutRight = (bleed + 4.9) / all.Width,
            CutTop = (bleed + 10) / all.Height,
            CutBottom = (bleed + 39.4) / all.Height,
        };
    }

    /// <summary>The same place as plain numbers, ready to be changed.</summary>
    /// <param name="art">Where it is now. If null, an automatic crop stays as it is.</param>
    public ArtCrop ByHand(PlacedArt? art) => !IsAutomatic || art is not var (area, picture) ? this : this with
    {
        IsAutomatic = false,
        Zoom = 1 / Math.Max(area.Width / picture.Width, area.Height / picture.Height),
        X = (area.CentreX - picture.X) / picture.Width,
        Y = (area.CentreY - picture.Y) / picture.Height,
    };

    /// <summary>The whole picture, in the area's units. Most of it may fall outside.</summary>
    public RectMm Place(double pictureWidth, double pictureHeight, RectMm area)
    {
        var scale = Math.Max(area.Width / pictureWidth, area.Height / pictureHeight) * Limit(Zoom, MinZoom, MaxZoom, 1);
        var (width, height) = (pictureWidth * scale, pictureHeight * scale);
        return new RectMm(
            area.CentreX - Hold(X, area.Width / width) * width,
            area.CentreY - Hold(Y, area.Height / height) * height,
            width, height);
    }

    /// <summary>What is left of a picture once it is cut.</summary>
    public RectMm Kept(RectMm picture)
    {
        var (left, right) = Ends(CutLeft, CutRight);
        var (top, bottom) = Ends(CutTop, CutBottom);
        return new RectMm(picture.X + left * picture.Width, picture.Y + top * picture.Height, (right - left) * picture.Width, (bottom - top) * picture.Height);
    }

    /// <summary>The whole picture, from where the part that is left lies.</summary>
    public RectMm Whole(RectMm kept)
    {
        var share = Kept(new RectMm(0, 0, 1, 1));
        var (width, height) = (kept.Width / share.Width, kept.Height / share.Height);
        return new RectMm(kept.X - share.X * width, kept.Y - share.Y * height, width, height);
    }

    /// <param name="at">Where the picture now ends on that side, from 0 at its left or top to 1.</param>
    public ArtCrop CutTo(ArtSide side, double at)
    {
        var (left, right) = Ends(CutLeft, CutRight);
        var (top, bottom) = Ends(CutTop, CutBottom);
        return side switch
        {
            ArtSide.Left => this with { CutLeft = Limit(at, 0, right - LeastKept, left) },
            ArtSide.Top => this with { CutTop = Limit(at, 0, bottom - LeastKept, top) },
            ArtSide.Right => this with { CutRight = 1 - Limit(at, left + LeastKept, 1, right) },
            _ => this with { CutBottom = 1 - Limit(at, top + LeastKept, 1, bottom) },
        };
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

    public ArtCrop ZoomBy(double factor) => this with { Zoom = Limit(Zoom * factor, MinZoom, MaxZoom, 1) };

    // Enough stays in view to take hold of again.
    // shown: the area's size as a share of the picture, above 1 when the picture is smaller.
    private static double Hold(double centre, double shown)
    {
        var inView = .25 * Math.Min(1, shown);
        return Limit(centre, inView - shown / 2, 1 - inView + shown / 2, .5);
    }

    private static (double From, double To) Ends(double before, double after)
    {
        var from = Limit(before, 0, 1 - LeastKept, 0);
        return (from, 1 - Limit(after, 0, 1 - LeastKept - from, 0));
    }

    // A hand-edited file could hold anything, even NaN.
    private static double Limit(double value, double low, double high, double otherwise) =>
        double.IsFinite(value) ? Math.Clamp(value, low, Math.Max(low, high)) : otherwise;
}

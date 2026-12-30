using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

// Turns the see-through boxes of a frame solid, in the colours they already have.
internal static class SolidParts
{
    /// <summary>How finely to draw a frame for <see cref="SeenThrough"/>.</summary>
    public const double PixelsPerMm = 4;

    // Up to the first it is left alone, as a shadow or a smooth edge. From the second on it is a box, and turns solid.
    private const int Faint = 26, Box = 72;

    // Boxes are drawn with a line around them.
    private const double Outline = .5;

    private static readonly byte[] Same = [.. Enumerable.Range(0, 256).Select(i => (byte)i)];
    private static readonly byte[] Solid = [.. Enumerable.Range(0, 256).Select(i => (byte)(255 * Math.Clamp((i - Faint) / (double)(Box - Faint), 0, 1)))];

    public static void DrawFrame(SKCanvas canvas, FrameLayout layout, FramePart solid, Action draw)
    {
        using var area = AreaOf(layout, solid);
        canvas.Save();
        canvas.ClipPath(area, SKClipOperation.Difference);
        draw();
        canvas.Restore();
        if (area.IsEmpty) return;
        canvas.Save();
        canvas.ClipPath(area);
        Draw(canvas, true, draw);
        canvas.Restore();
    }

    public static void Draw(SKCanvas canvas, bool isSolid, Action draw)
    {
        using var filter = isSolid ? SKColorFilter.CreateTable(Solid, Same, Same, Same) : null;
        using var paint = new SKPaint { ColorFilter = filter };
        if (isSolid) canvas.SaveLayer(paint);
        draw();
        if (isSolid) canvas.Restore();
    }

    // Boxes touch or overlap, so the later one gets what they share.
    private static SKPath AreaOf(FrameLayout layout, FramePart parts)
    {
        var area = new SKPath();
        foreach (var (part, box) in Boxes(layout))
        {
            using var shape = new SKPathBuilder();
            shape.AddRect(box.ToSkia());
            using var path = shape.Detach();
            using var before = area;
            area = before.Op(path, parts.HasFlag(part) ? SKPathOp.Union : SKPathOp.Difference);
        }
        return area;
    }

    private static IEnumerable<(FramePart Part, RectMm Box)> Boxes(FrameLayout layout)
    {
        if (layout.HasText) yield return (FramePart.Text, layout.Text.Inflate(Outline));
        yield return (FramePart.TypeLine, layout.Type.Inflate(Outline));
        var title = layout.Title.Inflate(Outline);
        if (layout.Real is { Look.IsLegendary: true, Plan: { Crown: not null, CrownArea: var crown } })
            title = new(crown.X, crown.Y, crown.Width, title.Bottom - crown.Y);
        yield return (FramePart.Title, title);
        if (layout.Real is { HasNameStrip: true, Plan.NameStrip: { } strip }) yield return (FramePart.RealName, strip.Strip);
    }

    /// <summary>The parts of a frame that art shows through.</summary>
    /// <param name="frame">With its corner box, and the bleed around it.</param>
    public static FramePart SeenThrough(FrameLayout layout, SKBitmap frame)
    {
        const double enough = .06;
        const int even = 6, opaque = 240;
        var boxes = Boxes(layout).Append((Part: FramePart.Stats, Box: layout.Stats)).Reverse().ToArray();
        var (all, seen) = (new int[boxes.Length], new int[boxes.Length]);
        var (pixels, width) = (frame.Pixels, frame.Width);
        for (var i = width; i < pixels.Length - width; i++)
        {
            var (x, y) = (InMm(i % width), InMm(i / width));
            var at = Array.FindIndex(boxes, b => x > b.Box.X && x < b.Box.Right && y > b.Box.Y && y < b.Box.Bottom);
            if (at < 0) continue;
            all[at]++;
            // A box is as see-through all around, while a shadow or a fade is not.
            if (pixels[i].Alpha is >= Box and < opaque && IsEven(i - 1) && IsEven(i + 1) && IsEven(i - width) && IsEven(i + width)) seen[at]++;

            bool IsEven(int near) => Math.Abs(pixels[near].Alpha - pixels[i].Alpha) <= even;
        }
        return boxes.Select((b, i) => seen[i] > all[i] * enough ? b.Part : FramePart.None).Aggregate(FramePart.None, (found, part) => found | part);

        static double InMm(int pixel) => (pixel + .5) / PixelsPerMm - ArtGeometry.MpcBleedMm;
    }
}

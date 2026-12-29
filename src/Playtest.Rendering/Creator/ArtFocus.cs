using System.Runtime.CompilerServices;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>
/// Finds what a picture is of, so it can be cropped to suit any frame without being asked.
/// It goes by what stands out from the background. All numbers are shares of the picture.
/// </summary>
/// <param name="Subject">Around everything that stands out.</param>
/// <param name="HeadX">The middle of the subject's top part, which on a person is the head.</param>
/// <param name="PlainTop">How much of the picture, from the top, is nothing but background.</param>
/// <param name="IsPlain">There is one plain background. Otherwise it is a full scene, where the subject is only a guess.</param>
/// <param name="Columns">How much stands out in each column of the small copy looked at.</param>
internal sealed record ArtFocus(SKRect Subject, double HeadX, double PlainTop, bool IsPlain, IReadOnlyList<double> Columns)
{
    private const int LookAt = 160;
    private const double Headroom = .07, MostZoom = 2.2;
    private static readonly ConditionalWeakTable<SKImage, ArtFocus> Known = [];

    /// <summary>A picture with a clear strip of background on top can be carried on upwards with more of the same.</summary>
    public bool CanGrowUp => PlainTop > .02;

    public static ArtFocus Of(SKImage picture) => Known.GetValue(picture, Find);

    /// <summary>Where the whole picture goes.</summary>
    /// <param name="area">What the picture has to cover.</param>
    /// <param name="seen">The part of it that no box is in front of.</param>
    public RectMm Place(double pictureWidth, double pictureHeight, RectMm area, RectMm seen)
    {
        var least = Math.Max(area.Width / pictureWidth, area.Height / pictureHeight);
        // Rather a little larger than a head behind the title, but never so large that it goes soft for nothing.
        for (var zoom = 1.0; zoom <= MostZoom; zoom += .02)
            if (Try(least * zoom) is { } fits)
                return fits;
        return Try(least, force: true)!.Value;

        RectMm? Try(double scale, bool force = false)
        {
            var (width, height) = (pictureWidth * scale, pictureHeight * scale);
            var (top, bottom) = (Subject.Top * height, Subject.Bottom * height);
            var room = Headroom * seen.Height;
            // What fits is centred. Of anything taller, the top matters most.
            var y = bottom - top <= seen.Height - 2 * room
                ? seen.CentreY - (top + bottom) / 2
                : seen.Y + room - top;

            var highest = area.Bottom - height;
            var lowest = CanGrowUp ? double.MaxValue : area.Y;
            // A full scene isn't enlarged for that: the guess is too rough, and more of the scene is better.
            if (!force && IsPlain && y < highest - .01) return null;
            // Without spare background, cutting a little off the top is better than a much larger picture.
            if (!force && y > lowest + .12 * seen.Height) return null;
            y = Math.Max(highest, Math.Min(y, lowest));

            var x = seen.CentreX - MiddleFor(seen.Width / width) * width;
            x = Math.Clamp(x, Math.Min(area.X, area.Right - width), Math.Max(area.X, area.Right - width));
            return new RectMm(x, y, width, height);
        }
    }

    /// <summary>The middle of the strip, this wide, that shows most of the subject and keeps the head in it.</summary>
    private double MiddleFor(double width)
    {
        if (width >= 1) return .5;
        var (best, most) = (HeadX, -1.0);
        for (var middle = width / 2; middle <= 1 - width / 2 + 1e-9; middle += .005)
        {
            if (Math.Abs(middle - HeadX) > width * .28) continue;
            var shows = 0.0;
            for (var i = 0; i < Columns.Count; i++)
                if (Math.Abs((i + .5) / Columns.Count - middle) <= width / 2)
                    shows += Columns[i];
            shows *= 1 - .3 * Math.Abs(middle - HeadX) / width; // between equals, the head nearer the middle
            if (shows > most) (best, most) = (middle, shows);
        }
        return best;
    }

    private static ArtFocus Find(SKImage picture)
    {
        var scale = Math.Min(1.0, (double)LookAt / Math.Max(picture.Width, picture.Height));
        var (width, height) = (Math.Max(4, (int)(picture.Width * scale)), Math.Max(4, (int)(picture.Height * scale)));
        using var small = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(small))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawImage(picture, new SKRect(0, 0, width, height), CustomCardRenderer.Shrinking);
        }
        var pixels = small.Pixels;
        SKColor At(int x, int y) => pixels[y * width + x];

        // The background is whatever most of the top edge and the upper sides are.
        var edge = Enumerable.Range(0, width).Select(x => At(x, 0))
            .Concat(Enumerable.Range(0, height / 2).SelectMany(y => new[] { At(0, y), At(width - 1, y) })).ToArray();
        var ground = new SKColor(Median(edge.Select(c => c.Red)), Median(edge.Select(c => c.Green)), Median(edge.Select(c => c.Blue)));
        var isPlain = edge.Count(c => Apart(c, ground) < 40) >= edge.Length * .85;

        var weights = new double[width, height];
        for (var y = 1; y < height - 1; y++)
            for (var x = 1; x < width - 1; x++)
            {
                var detail = Apart(At(x - 1, y), At(x + 1, y)) + Apart(At(x, y - 1), At(x, y + 1));
                weights[x, y] = isPlain
                    ? Math.Clamp(Math.Max(Apart(At(x, y), ground), detail) - 40, 0, 150)
                    // In a full scene, detail away from the edges is the best guess there is.
                    : Math.Max(0, detail - 30) * Math.Sin(Math.PI * x / width) * Math.Sin(Math.PI * y / height);
            }

        double[] rows = [.. Enumerable.Range(0, height).Select(y => Enumerable.Range(0, width).Sum(x => weights[x, y]))];
        double[] columns = [.. Enumerable.Range(0, width).Select(x => Enumerable.Range(0, height).Sum(y => weights[x, y]))];
        var total = rows.Sum();
        if (total <= 0) return new ArtFocus(new SKRect(0, 0, 1, 1), .5, 0, isPlain, columns);

        var spare = isPlain ? .004 : .12;
        var (top, bottom) = Ends(rows, spare);
        if (!isPlain) top = Ends(rows, .03).First; // rather some spare scene above a head than a head cut off
        var (left, right) = Ends(columns, spare);
        var subject = new SKRect((float)left / width, (float)top / height, (float)(right + 1) / width, (float)(bottom + 1) / height);

        var headX = .5;
        var headRows = Enumerable.Range(top, Math.Max(1, (bottom - top + 1) / 5)).ToArray();
        var head = Enumerable.Range(0, width).Select(x => headRows.Sum(y => weights[x, y])).ToArray();
        if (head.Sum() is > 0 and var all)
            headX = head.Select((w, x) => w * (x + .5)).Sum() / all / width;
        if (!isPlain) headX = (headX + .5) / 2;

        var plain = isPlain ? rows.TakeWhile(r => r <= 0).Count() - 1 : 0; // one row is left out as it may hold the first hair
        return new ArtFocus(subject, headX, Math.Max(0, (double)plain / height), isPlain, columns);

        (int First, int Last) Ends(double[] all, double share)
        {
            var (first, last) = (0, all.Length - 1);
            for (var sum = all[first]; sum <= total * share && first < last; sum += all[++first]) { }
            for (var sum = all[last]; sum <= total * share && last > first; sum += all[--last]) { }
            return (first, last);
        }
    }

    private static byte Median(IEnumerable<byte> values)
    {
        byte[] sorted = [.. values.Order()];
        return sorted[sorted.Length / 2];
    }

    private static int Apart(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);
}

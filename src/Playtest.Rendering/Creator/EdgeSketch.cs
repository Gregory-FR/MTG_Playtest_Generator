using System.Numerics;

namespace Playtest.Rendering.Creator;

// Carries a picture's colours on past its edges. Where a line runs into the edge, the colours follow the line's angle.
// Things cut off by the edge narrow to an end, and the backdrop closes behind them.
internal sealed class EdgeSketch(Vector3[] pixels, int width, int height, (int Left, int Top, int Right, int Bottom) known, double perMm, double bandMm)
{
    // From here on, an area counts as detailed rather than plain.
    private const float PlainDetail = 15;

    // How unlike the backdrop's colour something may be and still belong to it. Detail counts as unlike too.
    private const float MostApart = 50, DetailWeight = .35f;

    // With less of the backdrop than this along an edge, everything there simply carries on.
    private const float LeastBackdrop = .1f;

    // How far out a thing reaches for its width, and how much colours widen with every millimetre outwards.
    private const float Taper = 1;
    private const double Widening = .6;

    private readonly List<(Vector3 Colour, float Detail)> _border = [];

    private sealed record Edge(int Length, Vector3[] Colours, Vector3[] Areas, Vector3[] Changes, float[] Slants, float[] Trust, Vector3[] Backdrop, float[] Ends);

    /// <summary>How much of each pixel is a thing and not backdrop, from 0 to 1.</summary>
    public float[] Things { get; } = new float[pixels.Length];

    public Vector3[] Draw()
    {
        var (left, top, right, bottom) = known;
        var result = (Vector3[])pixels.Clone();
        // The backdrop is judged by all four sides, as a thing may fill most of one.
        _border.AddRange(Look(Measure(bottom - top, (along, out_) => (left - 1 - out_, top + along))));
        _border.AddRange(Look(Measure(bottom - top, (along, out_) => (right + out_, top + along))));
        _border.AddRange(Look(Measure(right - left, (along, out_) => (left + along, top - 1 - out_))));
        _border.AddRange(Look(Measure(right - left, (along, out_) => (left + along, bottom + out_))));

        var sums = new Vector3[pixels.Length];
        var weights = new float[pixels.Length];
        if (left > 0) Spread(left, bottom - top, (along, out_) => (left - 1 - out_, top + along), -top, height - top);
        if (right < width) Spread(width - right, bottom - top, (along, out_) => (right + out_, top + along), -top, height - top);
        if (top > 0) Spread(top, right - left, (along, out_) => (left + along, top - 1 - out_), -left, width - left);
        if (bottom < height) Spread(height - bottom, right - left, (along, out_) => (left + along, bottom + out_), -left, width - left);
        for (var i = 0; i < result.Length; i++)
            if (weights[i] > 0)
            {
                result[i] = sums[i] / weights[i];
                Things[i] /= weights[i];
            }
        return result;

        void Spread(int far, int length, Func<int, int, (int X, int Y)> at, int first, int end)
        {
            var edge = Read(length, at);
            Parallel.For(0, far, out_ =>
            {
                var (row, things) = Row(edge, out_ + 1, first, end);
                for (var along = first; along < end; along++)
                {
                    var (x, y) = at(along, out_);
                    // In a corner two edges meet, and share by how far out each one is.
                    var past = Math.Max(0, Math.Max(-along, along - length + 1));
                    var weight = (out_ + 1f) / (out_ + 1 + past);
                    sums[y * width + x] += row[along - first] * weight;
                    weights[y * width + x] += weight;
                    Things[y * width + x] += things[along - first] * weight;
                }
            });
        }
    }

    private static IEnumerable<(Vector3, float)> Look((Vector3[] Colours, Vector3[] Areas, Vector3[] Changes, Vector3[] Tensors) side) =>
        side.Areas.Zip(side.Tensors, (colour, t) => (colour, MathF.Sqrt(t.X + t.Y)));

    // How strongly the colours change along the edge, inwards, and both together, in the part of the picture beside it.
    private (Vector3[] Colours, Vector3[] Areas, Vector3[] Changes, Vector3[] Tensors) Measure(int length, Func<int, int, (int X, int Y)> at)
    {
        var deepest = 0;
        while (at(length / 2, -1 - deepest) is var (x, y) && x >= known.Left && x < known.Right && y >= known.Top && y < known.Bottom) deepest++;
        var depth = Math.Clamp((int)Math.Round(bandMm * perMm), Math.Min(3, deepest), deepest);
        Vector3 At(int along, int inwards)
        {
            var (x, y) = at(Math.Clamp(along, 0, length - 1), -1 - Math.Clamp(inwards, 0, deepest - 1));
            return pixels[y * width + x];
        }

        var (colours, changes) = (new Vector3[length], new Vector3[length]);
        var tensors = new Vector3[length];
        for (var i = 0; i < length; i++)
        {
            for (var d = 0; d < depth; d++)
            {
                var (a, b) = (At(i + 1, d) - At(i - 1, d), At(i, d + 1) - At(i, d - 1));
                tensors[i] += new Vector3(Vector3.Dot(a, a), Vector3.Dot(b, b), Vector3.Dot(a, b));
            }
            // The outermost pixels, so a sharp line stays sharp.
            colours[i] = depth > 1 ? (At(i, 0) * 2 + At(i, 1)) / 3 : At(i, 0);
        }

        // The colour of the area around each place: a circle, without what is clearly something else.
        var near = Soften(colours, .4 * perMm);
        var areas = new Vector3[length];
        Parallel.For(0, length, i =>
        {
            var (sum, weights, slope, middle, squares) = (Vector3.Zero, 0f, Vector3.Zero, 0f, 0f);
            for (var d = 0; d <= depth; d++)
                for (var along = Math.Max(0, i - depth); along <= Math.Min(length - 1, i + depth); along++)
                {
                    var far = (float)(d * d + (along - i) * (along - i)) / (depth * depth);
                    if (far > 1) continue;
                    var colour = At(along, d);
                    var weight = MathF.Exp(-(colour - near[i]).LengthSquared() / (2 * 35 * 35) - far) + 1e-6f;
                    sum += colour * weight;
                    weights += weight;
                    slope += colour * (weight * d);
                    middle += weight * d;
                    squares += weight * d * d;
                }
            areas[i] = sum / weights;
            middle /= weights;
            var spread = squares / weights - middle * middle;
            var change = spread > .1f ? (slope / weights - areas[i] * middle) / -spread : Vector3.Zero;
            changes[i] = Vector3.Clamp(change * depth, new(-30), new(30));
            // As it would be right at the edge.
            areas[i] += changes[i] * (middle / depth);
        });
        return (colours, areas, changes, Soften([.. tensors.Select(t => t / depth)], .5 * perMm));
    }

    private Edge Read(int length, Func<int, int, (int X, int Y)> at)
    {
        var (colours, areas, changes, tensors) = Measure(length, at);
        var (slants, trust) = (new float[length], new float[length]);
        for (var i = 0; i < length; i++)
        {
            var (a, b, c) = (tensors[i].X, tensors[i].Y, tensors[i].Z);
            var spread = MathF.Sqrt((a - b) * (a - b) + 4 * c * c);
            // The direction in which the colours change least, as sideways steps for each step outwards.
            var angle = .5f * MathF.Atan2(2 * c, a - b) + MathF.PI / 2;
            var (sideways, inwards) = (MathF.Cos(angle), MathF.Sin(angle));
            var isLine = spread / (a + b + 1) * Math.Clamp((a + b) / 900, 0, 1);
            // The sides of the picture itself are no lines.
            var fromCorner = Math.Clamp((Math.Min(i, length - 1 - i) / perMm - .7) / 1.5, 0, 1);
            trust[i] = isLine * isLine * inwards * inwards * (float)fromCorner;
            slants[i] = Math.Abs(inwards) < .3f ? 0 : -sideways / inwards;
        }
        var smooth = Soften([.. slants.Select((s, i) => new Vector3(s * (trust[i] + .02f), trust[i] + .02f, trust[i]))], .8 * perMm);
        var (backdrop, ends) = Backdrop(areas, [.. tensors.Select(t => MathF.Sqrt(t.X + t.Y))]);
        return new Edge(length, colours, areas, Soften(changes, 4 * perMm), [.. smooth.Select(v => v.X / v.Y * Math.Clamp(v.Z * 3, 0, 1))], [.. smooth.Select(v => v.Z)], backdrop, ends);
    }

    // What lies behind each place, and how far out the thing in front of it ends.
    private (Vector3[] Colours, float[] Ends) Backdrop(Vector3[] soft, float[] details)
    {
        var length = soft.Length;
        var ends = new float[length];
        Array.Fill(ends, float.PositiveInfinity);

        // The backdrop is the plainest and most common colour, with everything that shades into it.
        var best = 0;
        var most = 0f;
        for (var i = 0; i < length; i++)
        {
            var score = 0f;
            foreach (var (colour, change) in _border)
            {
                var (apart, detail) = (Apart(soft[i], colour), change / PlainDetail);
                score += MathF.Exp(-apart * apart / (2 * 28 * 28)) / (1 + detail * detail);
            }
            if (score > most) (most, best) = (score, i);
        }
        var isBackdrop = new bool[length];
        for (var i = 0; i < length; i++)
            isBackdrop[i] = Apart(soft[i], soft[best]) + DetailWeight * details[i] < MostApart;
        isBackdrop = Majority(isBackdrop, (int)Math.Ceiling(1.2 * perMm));
        var count = isBackdrop.Count(b => b);
        if (count < length * LeastBackdrop || count == length) return (soft, ends);

        var longest = (float)(20 * perMm);
        var behind = new Vector3[length];
        for (var i = 0; i < length; i++)
        {
            if (isBackdrop[i])
            {
                behind[i] = soft[i];
                continue;
            }
            var start = i;
            while (i + 1 < length && !isBackdrop[i + 1]) i++;
            var (before, after) = (start - 1, i + 1);
            for (var j = start; j <= i; j++)
            {
                var share = before < 0 ? 1 : after >= length ? 0 : (float)(j - before) / (after - before);
                behind[j] = before < 0 ? soft[after] : after >= length ? soft[before] : Vector3.Lerp(soft[before], soft[after], share);
                // Something cut off by the corner as well is only half in view.
                var half = before < 0 || after >= length ? i - start + 1 : (i - start + 1) / 2f;
                var inside = before < 0 ? after - j : after >= length ? j - before : Math.Min(j - before, after - j);
                ends[j] = longest * (1 - MathF.Exp(-Taper * half / longest)) * MathF.Pow(Math.Min(1, inside / half), .75f);
            }
        }
        return (Soften(behind, 1.5 * perMm), ends);
    }

    // Light and shade vary within a sky far more than its tint does.
    private static float Apart(Vector3 a, Vector3 b)
    {
        var difference = a - b;
        var light = Vector3.Dot(difference, new(.3f, .59f, .11f));
        return MathF.Sqrt(.25f * light * light + 4 * (difference - new Vector3(light)).LengthSquared() / 3);
    }

    private static bool[] Majority(bool[] values, int reach) => [.. values.Select((_, i) =>
    {
        var (first, last) = (Math.Max(0, i - reach), Math.Min(values.Length - 1, i + reach));
        var yes = 0;
        for (var j = first; j <= last; j++)
            if (values[j]) yes++;
        return 2 * yes > last - first + 1;
    })];

    // The colours at one distance from the edge, from first to end along it.
    private (Vector3[] Colours, float[] Things) Row(Edge edge, int distance, int first, int end)
    {
        var mm = distance / perMm;
        var (sums, weights, things) = (new Vector3[end - first], new float[end - first], new float[end - first]);
        var change = (float)(1 - Math.Exp(-mm / bandMm));
        // Sharp beside the picture, then the colour of the whole area.
        var blend = (float)(1 - Math.Exp(-mm / 1.5));
        // Past its ends too, so that the corners fill softly.
        var past = (int)Math.Min(distance * 1.5 + perMm, width + height);
        for (var place = -past; place < edge.Length + past; place++)
        {
            var i = Math.Clamp(place, 0, edge.Length - 1);
            var beyond = Math.Abs(place - i) / (edge.Ends[i] + 1);
            var ends = edge.Ends[i] * MathF.Sqrt(Math.Max(0, 1 - beyond * beyond));
            var thing = float.IsInfinity(edge.Ends[i]) ? 0 : Math.Clamp((ends - distance) / (float)(.5 * perMm) + .5f, 0, 1);
            var gone = float.IsInfinity(edge.Ends[i]) ? 0 : 1 - thing;
            var trust = i == place ? edge.Trust[i] * (1 - gone) : 0;
            var to = place + (i == place ? edge.Slants[i] * (1 - gone) * distance : 0) - first;
            var reach = (float)((.12 + (Widening - (Widening - .13) * Math.Clamp(Math.Max(trust, thing * .4) * 2, 0, 1)) * mm) * perMm) + .7f;
            var weight = (.08f + trust) / reach;
            var colour = Vector3.Lerp(Vector3.Lerp(edge.Colours[i], edge.Areas[i], blend) + edge.Changes[i] * change, edge.Backdrop[i], gone);
            for (var x = Math.Max(0, (int)(to - 2.5f * reach)); x <= Math.Min(sums.Length - 1, (int)(to + 2.5f * reach + 1)); x++)
            {
                var off = (x - to) / reach;
                var share = weight * MathF.Exp(-.5f * off * off);
                sums[x] += colour * share;
                weights[x] += share;
                things[x] += thing * share;
            }
        }
        // Nothing reaches the far corners, so they take what is nearest.
        var (from, to_) = (Array.FindIndex(weights, w => w > 1e-6f), Array.FindLastIndex(weights, w => w > 1e-6f));
        for (var x = 0; x < sums.Length; x++)
        {
            var near = Math.Clamp(x, from, to_);
            while (weights[near] <= 1e-6f) near--;
            things[x] = near < x ? things[near] : things[near] / weights[near];
            sums[x] = x == near ? sums[x] / weights[x] : near < x ? sums[near] : sums[near] / weights[near];
        }
        return (sums, things);
    }

    private static Vector3[] Soften(Vector3[] values, double sigma)
    {
        var reach = (int)Math.Ceiling(sigma * 2.5);
        return [.. Enumerable.Range(0, values.Length).Select(i =>
        {
            var (sum, weights) = (Vector3.Zero, 0f);
            for (var j = Math.Max(0, i - reach); j <= Math.Min(values.Length - 1, i + reach); j++)
            {
                var weight = (float)Math.Exp(-.5 * (i - j) * (i - j) / (sigma * sigma));
                sum += values[j] * weight;
                weights += weight;
            }
            return sum / weights;
        })];
    }
}

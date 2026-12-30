using System.Numerics;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

// Continues a picture past its edges. First it carries colours and straight lines on outwards, which gives a soft sketch.
// Then it covers the sketch with small pieces of the picture near that edge, chosen to fit both the sketch and each other.
internal sealed class GapPainter
{
    private const int PerMm = 4, FinePerMm = 11, Reach = 3, Levels = 4;

    // How strongly the sketch leads in things and in the backdrop, and how far a piece's colours may be changed to match it.
    private const float ThingWeight = 12, BackdropWeight = 40, MostTint = 20;

    // How far inside the edge the pieces come from, how far along it for things, how much farther for the backdrop,
    // and from how many of the picture's pixels lines and colours are read.
    private const double BandMm = 7, NearMm = 5, FarMm = 30, LinePixels = 40;

    private readonly OpenedArt _art;
    private readonly RectMm _picture, _whole, _area;

    private GapPainter(OpenedArt art, RectMm picture, RectMm whole, RectMm area) => (_art, _picture, _whole, _area) = (art, picture, whole, area);

    /// <param name="whole">The part of the picture to go by.</param>
    public static SKImage Sketch(OpenedArt art, RectMm picture, RectMm whole, RectMm area) => new Layer(new(art, picture, whole, area), PerMm).ToImage();

    /// <inheritdoc cref="Sketch"/>
    public static SKImage Paint(OpenedArt art, RectMm picture, RectMm whole, RectMm area, CancellationToken cancel)
    {
        var painter = new GapPainter(art, picture, whole, area);
        var finest = new Layer(painter, PerMm);
        Layer? layer = null;
        int[]? from = null;
        // Small first, so that large shapes are settled before details.
        for (var level = Levels - 1; level >= 0; level--)
        {
            var above = layer;
            layer = level == 0 ? finest : new Layer(painter, (double)PerMm / (1 << level), finest);
            from = layer.Improve(above, from, rounds: level == 0 ? 3 : 5, cancel);
        }
        return layer!.Finish(from!);
    }

    private Vector3[] Raster(double perMm, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            canvas.Scale((float)perMm);
            canvas.Translate((float)-_area.X, (float)-_area.Y);
            canvas.DrawImage(_art.Image, _picture.ToSkia(), CustomCardRenderer.Shrinking);
        }
        return Colours(bitmap);
    }

    // For a picture too small to have edges to go by.
    private Vector3 OneColour()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawImage(_art.Image, new SKRect(0, 0, 1, 1), CustomCardRenderer.Shrinking);
        }
        return Colours(bitmap)[0];
    }

    private static Vector3[] Colours(SKBitmap bitmap) => [.. bitmap.Pixels.Select(c => new Vector3(c.Red, c.Green, c.Blue))];

    private static SKImage ToImage(Vector3[] colours, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque))
        {
            Pixels = [.. colours.Select(c => new SKColor(Round(c.X), Round(c.Y), Round(c.Z)))],
        };
        return SKImage.FromBitmap(bitmap);

        static byte Round(float value) => (byte)Math.Clamp(MathF.Round(value), 0, 255);
    }

    private sealed class Layer
    {
        private readonly GapPainter _owner;
        private readonly double _perMm;
        private readonly int _w, _h, _left, _top, _right, _bottom; // the picture's whole pixels
        private readonly Vector3[] _now, _sketch, _soft;
        private readonly float[] _things;
        private readonly int[] _sources, _targets;
        private readonly bool[] _isSource;

        public Layer(GapPainter owner, double perMm, Layer? finest = null)
        {
            var (area, picture) = (owner._area, owner._whole);
            (_owner, _perMm) = (owner, perMm);
            (_w, _h) = ((int)Math.Ceiling(area.Width * perMm), (int)Math.Ceiling(area.Height * perMm));
            _left = Math.Max(0, (int)Math.Ceiling((picture.X - area.X) * perMm + .01));
            _top = Math.Max(0, (int)Math.Ceiling((picture.Y - area.Y) * perMm + .01));
            _right = Math.Min(_w, (int)Math.Floor((picture.Right - area.X) * perMm - .01));
            _bottom = Math.Min(_h, (int)Math.Floor((picture.Bottom - area.Y) * perMm - .01));
            _now = owner.Raster(perMm, _w, _h);
            (_sketch, _things) = finest is null ? Sketched() : Halved(finest, (int)Math.Round(finest._perMm / perMm));
            for (var i = 0; i < _now.Length; i++)
                if (!IsKnown(i % _w, i / _w)) _now[i] = _sketch[i];
            _soft = Blur(_now, Math.Max(1, (int)(perMm * .8)));

            _isSource = new bool[_w * _h];
            var depth = Math.Max(Reach * 2 + 2, (int)(BandMm * perMm));
            for (var y = _top + Reach; y < _bottom - Reach; y++)
                for (var x = _left + Reach; x < _right - Reach; x++)
                    _isSource[y * _w + x] = (_left > 0 && x < _left + depth) || (_top > 0 && y < _top + depth) || (_right < _w && x >= _right - depth) || (_bottom < _h && y >= _bottom - depth);
            _sources = [.. Enumerable.Range(0, _isSource.Length).Where(i => _isSource[i])];
            _targets = [.. Enumerable.Range(0, _isSource.Length).Where(i => !IsKnown(i % _w, i / _w))];
        }

        private (Vector3[], float[]) Sketched()
        {
            if (_right - _left < 2 || _bottom - _top < 2) return ([.. Enumerable.Repeat(_owner.OneColour(), _now.Length)], new float[_now.Length]);
            var sketch = new EdgeSketch(_now, _w, _h, (_left, _top, _right, _bottom), _perMm, LinePixels * _owner._picture.Width / _owner._art.Width);
            return (sketch.Draw(), sketch.Things);
        }

        private (Vector3[], float[]) Halved(Layer finest, int step)
        {
            var (colours, things) = (new Vector3[_now.Length], new float[_now.Length]);
            for (var i = 0; i < _now.Length; i++)
            {
                var count = 0;
                for (var y = i / _w * step; y < Math.Min(finest._h, (i / _w + 1) * step); y++)
                    for (var x = i % _w * step; x < Math.Min(finest._w, (i % _w + 1) * step); x++, count++)
                    {
                        colours[i] += finest._sketch[y * finest._w + x];
                        things[i] += finest._things[y * finest._w + x];
                    }
                colours[i] /= count;
                things[i] /= count;
            }
            return (colours, things);
        }

        private bool IsKnown(int x, int y) => x >= _left && x < _right && y >= _top && y < _bottom;

        public SKImage ToImage() => GapPainter.ToImage(_now, _w, _h);

        // For every pixel of the gap, the middle of the piece of picture to put there, or -1.
        public int[] Improve(Layer? above, int[]? aboveFrom, int rounds, CancellationToken cancel)
        {
            var from = new int[_now.Length];
            Array.Fill(from, -1);
            if (_sources.Length == 0) return from;
            Parallel.ForEach(_targets, t =>
            {
                var (x, y) = (t % _w, t / _w);
                if (above is not null && above._sources.Length > 0)
                {
                    var (ax, ay) = (Math.Min(x / 2, above._w - 1), Math.Min(y / 2, above._h - 1));
                    var s = aboveFrom![ay * above._w + ax];
                    if (s >= 0)
                    {
                        var guess = Math.Min(_h - 1, s / above._w * 2 + (y & 1)) * _w + Math.Min(_w - 1, s % above._w * 2 + (x & 1));
                        if (_isSource[guess]) from[t] = guess;
                    }
                }
                if (from[t] < 0) from[t] = Mirrored(x, y);
            });
            Vote(from);
            for (var round = 0; round < rounds; round++)
            {
                cancel.ThrowIfCancellationRequested();
                for (var pass = 0; pass < 3; pass++)
                    from = Search(from, round * 3 + pass + 1);
                Vote(from);
            }
            return from;
        }

        // The place as far inside the edge as this is outside, turning back where the pieces end.
        private int Mirrored(int x, int y)
        {
            var depth = Math.Max(1, (int)(BandMm * _perMm) - 2 * Reach);
            var s = Inside(y, _top, _bottom, _h) * _w + Inside(x, _left, _right, _w);
            return _isSource[s] ? s : _sources[Scramble(s, 0) % (uint)_sources.Length];

            int Inside(int at, int low, int high, int size)
            {
                var (first, last) = (low + Reach, Math.Max(low + Reach, high - Reach - 1));
                var room = Math.Min(depth, last - first);
                if (at < first && low > 0) return first + Fold(first - at, room);
                if (at > last && high < size) return last - Fold(at - last, room);
                return Math.Clamp(at, first, last);
            }

            static int Fold(int far, int room)
            {
                if (room <= 0) return 0;
                far %= 2 * room;
                return far > room ? 2 * room - far : far;
            }
        }

        private static readonly (int X, int Y)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1), (-5, 0), (5, 0), (0, -5), (0, 5)];

        private int[] Search(int[] from, int pass)
        {
            var next = (int[])from.Clone();
            Parallel.ForEach(_targets, t =>
            {
                var (x, y) = (t % _w, t / _w);
                var best = from[t];
                var least = Apart(t, best, float.MaxValue);
                foreach (var (dx, dy) in Around)
                {
                    var (nx, ny) = (x + dx, y + dy);
                    if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                    var n = ny * _w + nx;
                    // Beside the picture, the piece straight across the edge is tried too.
                    var s = from[n] >= 0 ? from[n] : IsKnown(nx, ny) ? n : -1;
                    if (s < 0) continue;
                    Try(s % _w - dx, s / _w - dy);
                }
                var spread = Math.Max(_w, _h);
                for (var i = 0u; spread > 1; i++, spread /= 3)
                {
                    var r = Scramble(t, (uint)pass * 16 + i);
                    Try(best % _w + (int)(r % (uint)(2 * spread + 1)) - spread, best / _w + (int)((r >> 16) % (uint)(2 * spread + 1)) - spread);
                }
                next[t] = best;

                void Try(int sx, int sy)
                {
                    if (sx < 0 || sy < 0 || sx >= _w || sy >= _h) return;
                    var s = sy * _w + sx;
                    if (s == best || !_isSource[s]) return;
                    if (Apart(t, s, least) is var apart && apart < least) (best, least) = (s, apart);
                }
            });
            return next;
        }

        private Vector3 Tint(int t, int s) => Vector3.Clamp(_sketch[t] - _soft[s], new(-MostTint), new(MostTint));

        private float Apart(int t, int s, float most)
        {
            var off = _sketch[t] - _soft[s];
            var tint = Tint(t, s);
            var sum = (BackdropWeight + (ThingWeight - BackdropWeight) * _things[t]) * (off - tint * .7f).LengthSquared();
            var (x, y, sx, sy) = (t % _w, t / _w, s % _w, s / _w);
            // From near the closest part of the edge, or a second wing appears where there should be sky.
            var (hx, hy) = (Math.Clamp(x, _left, _right - 1), Math.Clamp(y, _top, _bottom - 1));
            var away = (float)((Math.Sqrt((sx - hx) * (sx - hx) + (sy - hy) * (sy - hy)) - .4 * Math.Sqrt((x - hx) * (x - hx) + (y - hy) * (y - hy))) / _perMm - NearMm - FarMm * (1 - _things[t]));
            if (away > 0) sum += 4000 * away * away;
            for (var dy = -Reach; dy <= Reach && sum < most; dy++)
            {
                if (y + dy < 0 || y + dy >= _h) continue;
                for (var dx = -Reach; dx <= Reach; dx++)
                {
                    if (x + dx < 0 || x + dx >= _w) continue;
                    var difference = _now[(y + dy) * _w + x + dx] - _now[(sy + dy) * _w + sx + dx] - tint;
                    sum += difference.LengthSquared() * (IsKnown(x + dx, y + dy) ? 3 : 1);
                }
            }
            return sum;
        }

        private void Vote(int[] from)
        {
            var next = new Vector3[_targets.Length];
            Parallel.For(0, _targets.Length, i =>
            {
                var t = _targets[i];
                var (x, y) = (t % _w, t / _w);
                var (sum, weights) = (Vector3.Zero, 0f);
                for (var dy = -Reach; dy <= Reach; dy++)
                    for (var dx = -Reach; dx <= Reach; dx++)
                    {
                        var (nx, ny) = (x + dx, y + dy);
                        if (nx < 0 || ny < 0 || nx >= _w || ny >= _h || from[ny * _w + nx] is not (>= 0 and var s)) continue;
                        var weight = 1f / (1 + (dx * dx + dy * dy) * .8f);
                        sum += (_now[s - dy * _w - dx] + Tint(ny * _w + nx, s)) * weight;
                        weights += weight;
                    }
                next[i] = weights > 0 ? sum / weights : _sketch[t];
            });
            for (var i = 0; i < next.Length; i++) _now[_targets[i]] = next[i];
        }

        // The chosen pieces again, but from a sharper copy of the picture.
        public SKImage Finish(int[] from)
        {
            const double zoom = (double)FinePerMm / PerMm;
            var area = _owner._area;
            var (w, h) = ((int)Math.Ceiling(area.Width * FinePerMm), (int)Math.Ceiling(area.Height * FinePerMm));
            var fine = _owner.Raster(FinePerMm, w, h);
            var pixels = new Vector3[w * h];
            Parallel.For(0, h, y =>
            {
                for (var x = 0; x < w; x++)
                {
                    var (cx, cy) = ((x + .5) / zoom - .5, (y + .5) / zoom - .5);
                    var (x0, y0) = ((int)Math.Floor(cx), (int)Math.Floor(cy));
                    var (sum, weights) = (Vector3.Zero, 0f);
                    for (var ny = y0; ny <= y0 + 1; ny++)
                        for (var nx = x0; nx <= x0 + 1; nx++)
                        {
                            if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                            var weight = (float)((1 - Math.Abs(cx - nx)) * (1 - Math.Abs(cy - ny))) + 1e-4f;
                            var t = ny * _w + nx;
                            Vector3 colour;
                            if (from[t] is >= 0 and var s)
                            {
                                var fx = Math.Clamp((int)Math.Round(x + (s % _w - nx) * zoom), 0, w - 1);
                                var fy = Math.Clamp((int)Math.Round(y + (s / _w - ny) * zoom), 0, h - 1);
                                colour = fine[fy * w + fx] + Tint(t, s);
                            }
                            else colour = _now[t];
                            sum += colour * weight;
                            weights += weight;
                        }
                    pixels[y * w + x] = sum / weights;
                }
            });
            return GapPainter.ToImage(pixels, w, h);
        }

        private Vector3[] Blur(Vector3[] pixels, int reach)
        {
            var across = Line(pixels, (x, y) => y * _w + x, _w, _h, reach);
            return Line(across, (y, x) => y * _w + x, _h, _w, reach);

            static Vector3[] Line(Vector3[] from, Func<int, int, int> at, int length, int lines, int reach)
            {
                var result = new Vector3[from.Length];
                Parallel.For(0, lines, line =>
                {
                    for (var i = 0; i < length; i++)
                    {
                        var (sum, count) = (Vector3.Zero, 0);
                        for (var j = Math.Max(0, i - reach); j <= Math.Min(length - 1, i + reach); j++, count++)
                            sum += from[at(j, line)];
                        result[at(i, line)] = sum / count;
                    }
                });
                return result;
            }
        }

        // Looks random but is the same every time, so the screen and the print agree.
        private static uint Scramble(int a, uint b)
        {
            var h = (uint)a * 2654435761u ^ (b + 1) * 2246822519u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u;
            return h ^ h >> 16;
        }
    }
}

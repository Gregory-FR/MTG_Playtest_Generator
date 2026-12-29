using Playtest.Core.Layout;
using SkiaSharp;
using static Playtest.Rendering.Creator.Frames.Brush;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>
/// Frames in the spirit of the game's many looks, all drawn by the code here. No outside images are used.
/// The IDs are saved in files, so never change one.
/// </summary>
internal static class AlternateFrames
{
    private static readonly SKColor Ink = new(0x17, 0x15, 0x18), White = SKColors.White, Pale = new(0xF6, 0xF4, 0xEE);
    private static readonly SKColor Gold = new(0xC8, 0x9B, 0x3C), PaleGold = new(0xF3, 0xDD, 0x9B), DarkGold = new(0x6E, 0x4C, 0x12);
    private static readonly SKColor Paper = new(0xEE, 0xDF, 0xBD), Brown = new(0x5A, 0x3B, 0x1E);

    public static IReadOnlyList<IFrameStyle> All { get; } =
    [
        .. Everyday(), .. OverArt(), .. Precious(), .. Storied(), .. Playful(),
    ];

    private static RectMm R(double x, double y, double width, double height) => new(x, y, width, height);
    private static SKColor Mix(SKColor a, SKColor b, double share) => Pen.Mix(a, b, share);
    private static SKColor Hex(uint rgb) => new(0xFF000000 | rgb);
    private static SKColor Bright(SKColor c) => Mix(c, White, .45);

    /// <summary>The usual arrangement: name, art, type, text.</summary>
    private static FrameLayout Usual(SKColor ink, SKColor smallInk) => new()
    {
        Title = R(3.9, 4.3, 55.2, 6), RealName = R(7, 10.3, 0, 3.3),
        Art = R(4.7, 10.9, 53.6, 38.8),
        Type = R(3.9, 49.9, 55.2, 5.6), Text = R(4.7, 56, 53.6, 22.6),
        Stats = R(47.2, 77.4, 12, 5.2), SmallPrint = R(5, 81.9, 40, 4.8),
        BoxInk = ink, SmallPrintInk = smallInk,
    };

    /// <summary>For frames with a line near the bottom edge, which the small print has to stay above.</summary>
    private static FrameLayout Framed(SKColor ink, SKColor smallInk) => Usual(ink, smallInk) with { SmallPrint = R(5, 79, 40, 4.8) };

    /// <summary>The same boxes over art that covers the card.</summary>
    private static FrameLayout Full(SKColor ink) => Usual(ink, White) with { Art = Brush.Bleed, ShrinkTextTo = 8 };

    private static void Shade(Brush b, SKColor dark, byte strength = 220) =>
        b.Fade(R(Bleed.X, 64, Bleed.Width, Bleed.Bottom - 64), 0, (0, 64), (0, 82), dark.WithAlpha(0), dark.WithAlpha(strength));

    /// <summary>A black border around a coloured frame with rounded corners.</summary>
    private static void Bordered(Brush b, SKColor border, double grain = .16)
    {
        b.Fill(Bleed, border);
        var frame = R(2.9, 2.9, 57.2, 78.4);
        b.Ground(frame, 1.6);
        b.Grain(frame, 1.6, b.Colours.Deep, grain, .35, .5);
        b.Grain(frame, 1.6, White, grain * .7, .6, .3, 7);
    }

    private static IEnumerable<IFrameStyle> Everyday()
    {
        static void Bars(Brush b)
        {
            var c = b.Colours;
            b.Bar(b.Layout.Title, Mix(c.Panel, c.Ground, .12), c.Deep);
            b.Bar(b.Layout.Type, Mix(c.Panel, c.Ground, .12), c.Deep);
        }

        yield return new ThemedFrame("classic", "Classic", c => Usual(Ink, White),
            b => { Bordered(b, Black); b.Box(b.Layout.Art.Inflate(.4), 0, b.Colours.Deep); b.Box(b.Layout.Text.Inflate(.3), 0, b.Colours.Deep); },
            b => { b.Box(b.Layout.Text, 0, b.Colours.Panel); Bars(b); });

        yield return new ThemedFrame("white-border", "White border", c => Usual(Ink, Ink),
            b => { Bordered(b, Hex(0xF4F3F0)); b.Box(b.Layout.Art.Inflate(.4), 0, b.Colours.Deep); b.Box(b.Layout.Text.Inflate(.3), 0, b.Colours.Deep); },
            b => { b.Box(b.Layout.Text, 0, b.Colours.Panel); Bars(b); });

        yield return new ThemedFrame("frame-2003", "2003 style", c => Usual(Ink, White) with { Title = R(4.6, 4.4, 53.8, 5.8), Type = R(4.6, 50.1, 53.8, 5.2) },
            b =>
            {
                Bordered(b, Black, .3);
                b.Bevel(R(2.9, 2.9, 57.2, 78.4), .7, true, 90);
                b.Box(b.Layout.Art.Inflate(.7), 0, Mix(b.Colours.Ground, White, .5));
                b.Bevel(b.Layout.Art.Inflate(.7), .7, false);
            },
            b =>
            {
                b.Box(b.Layout.Text.Inflate(.6), 0, Mix(b.Colours.Ground, White, .4));
                b.Bevel(b.Layout.Text.Inflate(.6), .6, false, 100);
                b.Box(b.Layout.Text, 0, b.Colours.Panel);
                foreach (var bar in new[] { b.Layout.Title, b.Layout.Type })
                {
                    b.Box(bar, .8, b.Colours.Deep);
                    b.Fade(bar.Inflate(-.35), .6, (0, bar.Y), (0, bar.Bottom), White, Mix(b.Colours.Panel, b.Colours.Ground, .3));
                }
            });

        // The old frames print the name straight on the coloured frame.
        static FrameLayout Old(FramePalette c) => Usual(Ink, White) with
        {
            Title = R(4.6, 3.6, 53.8, 5.8), RealName = R(8, 9.2, 0, 3.1), Art = R(6.6, 9.8, 49.8, 38.2),
            Type = R(5.2, 48.8, 52.6, 5.2), Text = R(6.6, 54.4, 49.8, 22.4), Stats = R(47, 77.3, 11.6, 5), TitleInk = OnGround(c),
            StatsBox = (c.Ground, c.Deep, OnGround(c)), SmallPrint = R(6.6, 77.3, 39, 4.8), SmallPrintInk = OnGround(c),
        };
        static SKColor OnGround(FramePalette c) => c.GroundInk.Red > 128 ? White : Ink;

        yield return new ThemedFrame("retro", "Retro 1997", Old,
            b =>
            {
                b.Fill(Bleed, Black);
                var frame = R(3, 3, 57, 82);
                b.Ground(frame, 1.2);
                b.Grain(frame, 1.2, b.Colours.Deep, .5, .22, .3, 3);
                b.Grain(frame, 1.2, White, .22, .7, .7, 9);
                b.Bevel(frame, 1, true, 95);
                b.Box(b.Layout.Art.Inflate(1), 0, b.Colours.Ground);
                b.Bevel(b.Layout.Art.Inflate(1), 1, false, 130);
            },
            b =>
            {
                var text = b.Layout.Text;
                b.Box(text, 0, Mix(b.Colours.Panel, b.Colours.Ground, .22));
                b.Grain(text, 0, White, .3, .12, .16, 5);
                b.Bevel(text.Inflate(.8), .8, false, 120);
            });

        yield return new ThemedFrame("original", "Original 1993", Old,
            b =>
            {
                b.Fill(Bleed, Black);
                var frame = R(3, 3, 57, 82);
                b.Ground(frame, 2.2);
                b.Grain(frame, 2.2, b.Colours.Deep, .38, .5, .5, 4);
                b.Grain(frame, 2.2, White, .16, 1.1, 1.1, 8);
                b.Outline(frame.Inflate(-.9), 1.6, Mix(b.Colours.Ground, White, .35).WithAlpha(150), .3);
                b.Box(b.Layout.Art.Inflate(1.1), 0, Mix(b.Colours.Ground, White, .3));
                b.Box(b.Layout.Art.Inflate(.35), 0, Ink);
            },
            b =>
            {
                var text = b.Layout.Text;
                b.Box(text.Inflate(.9), 0, Mix(b.Colours.Ground, White, .3));
                b.Box(text.Inflate(.2), 0, Ink);
                b.Box(text, 0, Mix(b.Colours.Panel, Paper, .5));
                b.Grain(text, 0, b.Colours.Ground, .16, .9, .9, 6);
            });

        yield return new ThemedFrame("future", "Future", c => Usual(Ink, White) with
        {
            Title = R(8.6, 4.2, 50.4, 6), RealName = R(14, 10.2, 0, 3.3), Art = R(6.4, 10.6, 52.4, 38.6),
            Type = R(8.6, 50, 50.4, 5.4), Text = R(6.4, 55.8, 52.4, 22.2),
        },
            b =>
            {
                b.Fill(Bleed, Black);
                b.Ground(R(2.6, 2.6, 57.8, 79), 7);
                b.Grain(R(2.6, 2.6, 57.8, 79), 7, White, .3, .05, .8, 3);
                // A spine of studs down the left, getting smaller.
                for (var i = 0; i < 9; i++)
                {
                    b.Dot(4.5, 14 + i * 7.4, 1.35 - i * .09, b.Colours.Deep);
                    b.Dot(4.3, 13.8 + i * 7.4, .8 - i * .05, Bright(b.Colours.Ground));
                }
            },
            b =>
            {
                b.Outline(b.Layout.Art, 0, b.Colours.Deep, .5);
                b.Box(b.Layout.Text, 2.5, b.Colours.Panel, b.Colours.Deep);
                b.Box(b.Layout.Title, 3, b.Colours.Panel, b.Colours.Deep);
                b.Box(b.Layout.Type, 2.7, Mix(b.Colours.Panel, b.Colours.Ground, .2), b.Colours.Deep);
            });
    }

    private static IEnumerable<IFrameStyle> OverArt()
    {
        yield return new ThemedFrame("extended", "Extended art", c => Usual(Ink, White) with { Art = R(Bleed.X, Bleed.Y, Bleed.Width, 53 - Bleed.Y) },
            b => { b.Fill(Bleed, Black); },
            b =>
            {
                var c = b.Colours;
                b.Fill(R(Bleed.X, 52.6, Bleed.Width, Bleed.Bottom - 52.6), Black);
                b.Ground(R(2.9, 52.6, 57.2, 28.7), .8);
                b.Grain(R(2.9, 52.6, 57.2, 28.7), .8, c.Deep, .2);
                b.Box(b.Layout.Text, 0, c.Panel, c.Deep);
                b.Bar(b.Layout.Title, Mix(c.Panel, c.Ground, .12), c.Deep, .4);
                b.Bar(b.Layout.Type, Mix(c.Panel, c.Ground, .12), c.Deep, .4);
            });

        yield return new ThemedFrame("glass", "Clear boxes", c => Full(Ink) with { SmallPrintInk = White, StatsBox = (c.Panel, c.Deep, Ink) },
            b => b.Ground(Bleed, 0),
            b =>
            {
                Shade(b, Black);
                var panel = b.Colours.Panel;
                if (b.Layout.HasText) b.Box(b.Layout.Text, 1, panel.WithAlpha(205), b.Colours.Deep);
                b.Bar(b.Layout.Title, panel.WithAlpha(232), b.Colours.Deep, .4);
                b.Bar(b.Layout.Type, panel.WithAlpha(238), b.Colours.Deep, .4);
            });

        yield return new ThemedFrame("textless", "Art only, no rules", c => Full(White) with
        {
            HasText = false, ShrinkTextTo = 0, Type = R(3.9, 50.9, 42.5, 5.4),
            TitleInk = White,
        },
            b => b.Ground(Bleed, 0),
            b =>
            {
                b.Fade(R(Bleed.X, Bleed.Y, Bleed.Width, 20), 0, (0, 2), (0, 17), Black.WithAlpha(190), Black.WithAlpha(0));
                Shade(b, Black, 235);
                using var under = Pen.Polygon((4, 79.6), (59, 79.6));
                b.GroundLine(under, .5, Bright);
            });

        yield return new ThemedFrame("neon", "Neon", c => Full(Hex(0xF3F6FF)) with { StatsBox = (Hex(0x0B0A1C), Bright(c.Ground), White), SmallPrint = R(5, 79.6, 40, 4.8), Title = R(5.2, 4.3, 52.6, 6), Type = R(5.2, 49.9, 52.6, 5.6), Text = R(5.2, 56, 52.6, 22.6) },
            b => b.Fill(Bleed, Hex(0x0B0A1C)),
            b =>
            {
                var night = Hex(0x0B0A1C);
                Shade(b, night, 235);
                var tint = Mix(b.Colours.Ground, White, .15);
                var other = b.Colours.Second?.Ground ?? Hex(0xFF3FA8);
                if (b.Layout.HasText) { b.Box(b.Layout.Text, 0, night.WithAlpha(205)); GlowBox(b.Layout.Text, tint, 0); }
                b.Box(b.Layout.Title, 1, night.WithAlpha(215)); GlowBox(b.Layout.Title, other, 1);
                b.Box(b.Layout.Type, 1, night.WithAlpha(225)); GlowBox(b.Layout.Type, other, 1);
                GlowBox(R(2, 2, 59, 84), tint, 2.4);

                void GlowBox(RectMm area, SKColor colour, double corner)
                {
                    using var shape = Round(area, corner);
                    b.Glow(shape, colour, .3, .7);
                }
            });

        yield return new ThemedFrame("brush", "Ink brush", c => Full(Pale) with { StatsBox = (Hex(0x121013), c.Ground, Pale) },
            b => b.Fill(Bleed, Hex(0x121013)),
            b =>
            {
                var ink = Hex(0x121013);
                Shade(b, ink, 240);
                Stroke(b.Layout.Title, 1);
                if (b.Layout.HasText) { b.Box(b.Layout.Text, .5, ink.WithAlpha(212)); }
                Stroke(b.Layout.Type, 4);

                // Ragged ends, like a dry brush lifted off the page.
                void Stroke(RectMm a, int seed)
                {
                    b.Fill(a with { X = a.X + 1, Width = a.Width - 3 }, ink.WithAlpha(235));
                    for (var i = 0; i < 9; i++)
                    {
                        var y = a.Y + .35 + i * (a.Height - .7) / 8;
                        var reach = (i * 7 + seed * 3) % 5 * .55;
                        b.Line(ink.WithAlpha(235), .6, (a.X - 2 + reach, y), (a.Right + 1.8 - (4 - reach) * .5, y));
                    }
                    using var under = Pen.Polygon((a.X, a.Bottom + .35), (a.Right - 6, a.Bottom + .1));
                    b.GroundLine(under, .55, c => Mix(c, White, .1));
                }
            });
    }

    private static IEnumerable<IFrameStyle> Precious()
    {
        yield return new ThemedFrame("etched", "Etched metal", c => Framed(Pale, Pale) with { StatsBox = (Mix(c.Deep, Black, .5), Bright(c.Ground), Pale) },
            b =>
            {
                b.Fill(Bleed, Black);
                var frame = R(1.8, 1.8, 59.4, 84.4);
                b.Ground(frame, 2);
                b.Fade(frame, 2, (0, 0), (63, 88), White.WithAlpha(120), Black.WithAlpha(60), White.WithAlpha(95), Black.WithAlpha(90), White.WithAlpha(60));
                b.Grain(frame, 2, White, .3, .04, 1.6, 2);
                b.Box(R(3.1, 3.1, 56.8, 81.8), 1.4, Mix(b.Colours.Deep, Black, .55));
                b.Outline(b.Layout.Art.Inflate(.35), 0, Bright(b.Colours.Ground), .3);
            },
            b =>
            {
                var dark = Mix(b.Colours.Deep, Black, .4);
                foreach (var box in new[] { b.Layout.Title, b.Layout.Type, b.Layout.Text })
                {
                    b.Box(box, .7, dark);
                    using var edge = Round(box, .7);
                    b.GroundLine(edge, .3, Bright);
                }
            });

        yield return new ThemedFrame("starfield", "Starfield", c => Usual(Ink, White),
            b =>
            {
                b.Fill(Bleed, Black);
                var frame = R(2.9, 2.9, 57.2, 78.4);
                b.Ground(frame, 1.6, c => Mix(c, Hex(0x0A1030), .62));
                b.Grain(frame, 1.6, Mix(b.Colours.Ground, White, .35), .5, .1, .14, 5);
                var spots = new Random(11); // the same sky every time
                using var sky = Round(frame, 1.6);
                b.Within(sky, true, () =>
                {
                    for (var i = 0; i < 260; i++)
                        b.Dot(3 + spots.NextDouble() * 57, 3 + spots.NextDouble() * 78, .06 + Math.Pow(spots.NextDouble(), 5) * .4, White.WithAlpha((byte)spots.Next(110, 255)));
                });
                b.Outline(b.Layout.Art.Inflate(.3), 0, PaleGold, .4);
            },
            b =>
            {
                b.Box(b.Layout.Text, 0, b.Colours.Panel.WithAlpha(232), PaleGold);
                b.Bar(b.Layout.Title, b.Colours.Panel, PaleGold, .4);
                b.Bar(b.Layout.Type, b.Colours.Panel, PaleGold, .4);
            });

        yield return new ThemedFrame("snow", "Snow", c => Usual(Ink, White),
            b =>
            {
                Bordered(b, Black);
                var frame = R(2.9, 2.9, 57.2, 78.4);
                b.Fade(frame, 1.6, (0, 0), (30, 84), White.WithAlpha(190), Hex(0xBFE0F2).WithAlpha(120), White.WithAlpha(30));
                b.Grain(frame, 1.6, White, .6, .3, .3, 12);
                for (var i = 0; i < 22; i++) // ice cracks
                {
                    var (x, y) = (3.5 + i * 37 % 56, 4 + i * 23 % 75);
                    b.Line(White.WithAlpha(150), .15, (x, y), (x + 1.8, y + 2.4), (x + 1.2, y + 4), (x + 3, y + 5.6));
                }
                b.Box(b.Layout.Art.Inflate(.4), 0, White);
            },
            b =>
            {
                b.Box(b.Layout.Text, 0, Mix(b.Colours.Panel, White, .4), Hex(0x8DB7CE));
                foreach (var bar in new[] { b.Layout.Title, b.Layout.Type })
                {
                    b.Bar(bar, Mix(b.Colours.Panel, White, .4), Hex(0x8DB7CE));
                    for (var x = bar.X + 1; x < bar.Right - 1; x += 2.1) // drifts along the top
                        b.Dot(x, bar.Y + .1, .75 + Math.Abs(Math.Sin(x * 1.7)) * .5, White);
                }
            });

        yield return new ThemedFrame("brass", "Brass invention", c => Framed(Ink, PaleGold) with { ArtCorner = 4, StatsBox = (PaleGold, DarkGold, Ink), SmallPrint = R(13.5, 79, 32, 4.8) },
            b =>
            {
                b.Fade(Bleed, 0, (0, 0), (63, 88), Hex(0x3A2508), Hex(0x24160A), Hex(0x3A2508));
                var frame = R(2, 2, 59, 84);
                b.Fade(frame, 3, (0, 0), (63, 60), PaleGold, Gold, DarkGold, Gold, PaleGold);
                b.Grain(frame, 3, Brown, .25, .05, 1.2);
                b.Ground(R(3.2, 3.2, 56.6, 78), 2, c => Mix(c, Brown, .35));
                b.Corners(R(2, 2, 59, 80.4), () =>
                {
                    b.Dot(4.6, 4.6, 4.2, DarkGold);
                    for (var i = 0; i < 12; i++) // a cog
                        b.Dot(4.6 + Math.Cos(i * Math.PI / 6) * 4.2, 4.6 + Math.Sin(i * Math.PI / 6) * 4.2, .65, Gold);
                    b.Ring(4.6, 4.6, 3.5, PaleGold, .5);
                    b.Ring(4.6, 4.6, 1.8, Gold, .4);
                });
                using var edge = Pen.Facet(b.Layout.Art.Inflate(.6), b.Layout.ArtCorner);
                Pen.Shape(b.Canvas, edge, Gold);
            },
            b =>
            {
                foreach (var box in new[] { b.Layout.Text, b.Layout.Title, b.Layout.Type })
                {
                    b.Box(box, 1.6, Mix(b.Colours.Panel, PaleGold, .3), DarkGold, .7);
                    b.Outline(box, 1.6, PaleGold, .25);
                    foreach (var x in new[] { box.X + .9, box.Right - .9 }) b.Dot(x, box.CentreY, .45, DarkGold);
                }
            });

        yield return new ThemedFrame("deco", "Art deco", c => Framed(Pale, PaleGold) with { ArtCorner = 5, StatsBox = (Black, Gold, PaleGold), CentreTitle = false },
            b =>
            {
                b.Fill(Bleed, Hex(0x0F0F14));
                b.Ground(R(3, 3, 57, 82), 0, c => Mix(c, Hex(0x0F0F14), .72));
                foreach (var inset in new[] { 1.6, 2.3 }) b.Outline(R(inset, inset, 63 - 2 * inset, 88 - 2 * inset), 0, Gold, .25);
                b.Corners(R(3, 3, 57, 82), () =>
                {
                    for (var i = 0; i <= 6; i++) // a fan of rays
                        b.Line(Gold, .22, (0, 0), (Math.Cos(i * Math.PI / 12) * 13, Math.Sin(i * Math.PI / 12) * 13));
                });
                using var edge = Pen.Facet(b.Layout.Art.Inflate(.8), b.Layout.ArtCorner);
                Pen.Shape(b.Canvas, edge, Hex(0x0F0F14), Gold, .35);
            },
            b =>
            {
                foreach (var box in new[] { b.Layout.Text, b.Layout.Title, b.Layout.Type })
                {
                    using (var shape = Pen.Facet(box, 1.4)) Pen.Shape(b.Canvas, shape, Hex(0x16161D), Gold, .35);
                    using var inner = Pen.Facet(box.Inflate(-.55), 1.1);
                    using var line = Pen.Line(Gold.WithAlpha(130), .15);
                    b.Canvas.DrawPath(inner, line);
                }
            });

        yield return new ThemedFrame("temple", "Temple gold", c => Usual(PaleGold, PaleGold) with
        {
            Title = R(8.4, 4.3, 46.2, 6), RealName = R(11, 10.3, 0, 3.3), Art = R(8.8, 10.9, 45.4, 40), Type = R(8.4, 51, 46.2, 5.4), Text = R(8.8, 56.8, 45.4, 21.8),
            Stats = R(43.4, 79.2, 11.4, 5), SmallPrint = R(9, 80, 33, 4.8), StatsBox = (Hex(0x1B1710), Gold, PaleGold),
        },
            b =>
            {
                b.Fill(Bleed, Hex(0x1B1710));
                b.Grain(Bleed, 0, Hex(0x5B4A2C), .5, .3, .3);
                foreach (var x in new[] { 1.6, 55.8 }) // a column of stacked stones each side
                    for (var i = 0; i < 12; i++)
                    {
                        var stone = R(x, 2 + i * 7, 5.6, 6.6);
                        b.Fade(stone, .5, (x, 0), (x + 5.6, 0), DarkGold, PaleGold, Gold, DarkGold);
                        b.Ground(R(x + 1.7, stone.Y + 1.7, 2.2, 3.2), 1.1);
                        b.Outline(R(x + 1.7, stone.Y + 1.7, 2.2, 3.2), 1.1, DarkGold, .25);
                    }
                b.Outline(b.Layout.Art.Inflate(.35), 0, Gold, .5);
            },
            b =>
            {
                foreach (var box in new[] { b.Layout.Text, b.Layout.Title, b.Layout.Type }) b.Box(box, .4, Hex(0x1B1710).WithAlpha(250), Gold, .4);
            });
    }

    private static IEnumerable<IFrameStyle> Storied()
    {
        static void Old(Brush b, SKColor paper, SKColor stain)
        {
            b.Fill(Bleed, paper);
            b.Grain(Bleed, 0, stain, .3, .07, .07, 3);
            b.Grain(Bleed, 0, stain, .16, .9, .9, 4);
        }

        yield return new ThemedFrame("storybook", "Storybook", c => Framed(Hex(0x2B1D10), Brown) with { ArtCorner = 2, StatsBox = (Paper, Brown, Hex(0x2B1D10)), SmallPrint = R(15, 79, 31, 4.8) },
            b =>
            {
                Old(b, Paper, Hex(0xB08A50));
                b.Ground(R(1.5, 1.5, 60, 85), 2.5, strength: 215);
                b.Box(R(3.3, 3.3, 56.4, 81.4), 2, Paper);
                b.Grain(R(3.3, 3.3, 56.4, 81.4), 2, Hex(0xB08A50), .25, .1, .1);
                b.Corners(R(1.5, 1.5, 60, 85), () =>
                {
                    foreach (var (dark, width) in new[] { (Mix(b.Colours.Deep, Black, .3), .9), (PaleGold, .4) }) // curling vines
                    {
                        b.Curve(dark, width, (.9, 17), (.9, 9, 2, 3, 8, 2), (11, 1.5, 12, 4.5, 9.6, 4.8), (8, 5, 8, 3.4, 9.2, 3.6));
                        b.Curve(dark, width, (17, .9), (9, .9, 3, 2, 2, 8), (1.5, 11, 4.5, 12, 4.8, 9.6), (5, 8, 3.4, 8, 3.6, 9.2));
                    }
                });
                using var edge = Pen.Facet(b.Layout.Art.Inflate(.5), b.Layout.ArtCorner);
                Pen.Shape(b.Canvas, edge, Brown);
            },
            b =>
            {
                b.Box(b.Layout.Title, 2.6, Hex(0xF8EED6), Brown, .4);
                b.Box(b.Layout.Type, 2.4, Hex(0xF8EED6), Brown, .4);
                b.Box(b.Layout.Text, 1, Hex(0xF8EED6), Brown);
            });

        yield return new ThemedFrame("stained-glass", "Stained glass", c => Full(Ink) with { StatsBox = (c.Panel, Black, Ink), Art = R(3, 3, 57, 82) },
            b =>
            {
                b.Fill(Bleed, Black);
            },
            b =>
            {
                var lead = Hex(0x141317);
                var panes = new[] { b.Colours.Ground, b.Colours.Second?.Ground ?? Mix(b.Colours.Ground, Gold, .45), Bright(b.Colours.Ground), Gold };
                using var window = Arch(R(8.5, 11.5, 46, 80));
                using var inside = Round(R(3, 3, 57, 82), .5);
                b.Within(window, false, () => b.Within(inside, true, () =>
                {
                    // Coloured panes between the arch and the edge of the card.
                    for (var i = 0; i < 26; i++)
                    {
                        var (a, z) = (Math.PI * (1 + i / 26.0), Math.PI * (1 + (i + 1) / 26.0));
                        b.Polygon(panes[i % 4].WithAlpha(225), lead, .55, (31.5, 34), (31.5 + Math.Cos(a) * 70, 34 + Math.Sin(a) * 70), (31.5 + Math.Cos(z) * 70, 34 + Math.Sin(z) * 70));
                    }
                    for (var i = 0; i < 10; i++)
                        foreach (var x in new[] { 3.0, 54.5 }) b.Polygon(panes[(i + 1) % 4].WithAlpha(225), lead, .55, (x, 34 + i * 5.2), (x + 5.5, 34 + i * 5.2), (x + 5.5, 39.2 + i * 5.2), (x, 39.2 + i * 5.2));
                }));
                using (var line = Pen.Line(lead, 1.2)) b.Canvas.DrawPath(window, line);
                b.Fill(R(3, 79, 57, 6), lead);
                if (b.Layout.HasText) b.Box(b.Layout.Text, 0, b.Colours.Panel.WithAlpha(238), lead, .9);
                b.Box(b.Layout.Title, .6, b.Colours.Panel, lead, .9);
                b.Box(b.Layout.Type, .6, Mix(b.Colours.Panel, b.Colours.Ground, .25), lead, .9);
            });

        static SKPath Arch(RectMm a)
        {
            using var path = new SKPathBuilder();
            path.MoveTo((float)a.X, (float)a.Bottom);
            path.LineTo((float)a.X, (float)(a.Y + 24));
            path.QuadTo((float)a.X, (float)(a.Y + 8), (float)a.CentreX, (float)a.Y);
            path.QuadTo((float)a.Right, (float)(a.Y + 8), (float)a.Right, (float)(a.Y + 24));
            path.LineTo((float)a.Right, (float)a.Bottom);
            path.Close();
            return path.Detach();
        }

        yield return new ThemedFrame("scroll", "Scroll", c => Usual(Hex(0x2B1D10), Paper) with { StatsBox = (Hex(0xF3E6C6), Brown, Hex(0x2B1D10)) },
            b =>
            {
                b.Fill(Bleed, Hex(0x1A120B));
                b.Ground(R(1.6, 1.6, 59.8, 84.8), 2, c => Mix(c, Hex(0x1A120B), .6));
                Sheet(R(3.4, 6, 56.2, 74));
                foreach (var y in new[] { 3.0, 77.6 }) // the rolled ends
                {
                    b.Fade(R(2.4, y, 58.2, 4.8), 2.2, (0, y), (0, y + 4.8), Hex(0xC9A971), Hex(0xFBF0D2), Hex(0xB08A50), Brown);
                    foreach (var x in new[] { .9, 59.7 }) b.Fade(R(x, y + .5, 2.4, 3.8), 1, (0, y), (0, y + 4.4), Gold, PaleGold, DarkGold);
                }
                b.Outline(b.Layout.Art.Inflate(.4), 0, Brown, .5);

                void Sheet(RectMm area)
                {
                    b.Box(area, 0, Hex(0xF0E0BA));
                    b.Grain(area, 0, Hex(0xB08A50), .35, .08, .08);
                    b.Grain(area, 0, Brown, .1, .9, .9);
                }
            },
            b =>
            {
                b.Box(b.Layout.Title, 2.2, Hex(0xF7EACB), Brown, .4);
                b.Line(Brown, .3, (6, b.Layout.Type.Y + .2), (57, b.Layout.Type.Y + .2));
                b.Line(Brown, .3, (6, b.Layout.Type.Bottom), (57, b.Layout.Type.Bottom));
                b.Polygon(b.Colours.Ground, Brown, .25, (31.5, b.Layout.Type.Bottom - .9), (32.6, b.Layout.Type.Bottom), (31.5, b.Layout.Type.Bottom + .9), (30.4, b.Layout.Type.Bottom));
            });

        yield return new ThemedFrame("archive", "Old archive", c => Framed(Hex(0x231A12), PaleGold) with { StatsBox = (Hex(0xF3E9D2), Gold, Hex(0x231A12)) },
            b =>
            {
                b.Ground(Bleed, 0, c => Mix(c, Black, .35), deep: true);
                b.Grain(Bleed, 0, Black, .4, .4, .4);
                using var band = Round(R(3.4, 3.4, 56.2, 81.2), .5);
                b.Within(band, false, () =>
                {
                    for (var i = 0; i < 16; i++) // diamonds along the sides
                        foreach (var x in new[] { 1.9, 61.1 }) Diamond(x, 3.6 + i * 5.4);
                    for (var i = 0; i < 11; i++)
                        foreach (var y in new[] { 1.9, 86.1 }) Diamond(4.5 + i * 5.4, y);
                });
                b.Outline(R(3.4, 3.4, 56.2, 81.2), .5, Gold, .5);
                b.Outline(R(.4, .4, 62.2, 87.2), .5, Gold, .3);
                b.Outline(b.Layout.Art.Inflate(.4), 0, Gold, .5);

                void Diamond(double x, double y) =>
                    b.Polygon(Bright(b.Colours.Ground), Gold, .2, (x, y - 1.9), (x + 1, y), (x, y + 1.9), (x - 1, y));
            },
            b =>
            {
                foreach (var box in new[] { b.Layout.Text, b.Layout.Title, b.Layout.Type })
                {
                    b.Box(box, 0, Hex(0xF3E9D2), Gold, .5);
                    b.Grain(box, 0, Hex(0xB08A50), .2, .15, .15);
                }
            });

        yield return new ThemedFrame("knotwork", "Knotwork", c => Framed(Pale, Pale) with { StatsBox = (Hex(0x1C1A1A), Hex(0xB9B2A4), Pale) },
            b =>
            {
                b.Fill(Bleed, Hex(0x1C1A1A));
                b.Grain(Bleed, 0, Hex(0x4A403A), .5, .06, .9);
                using var middle = Round(R(4.2, 4.2, 54.6, 79.6), .5);
                b.Within(middle, false, () =>
                {
                    foreach (var phase in new[] { 0, Math.PI }) // two strands crossing over and over
                    {
                        Strand(phase, true); Strand(phase, false);
                    }
                });
                b.Outline(R(4.2, 4.2, 54.6, 79.6), .5, Hex(0xB9B2A4), .35);

                void Strand(double phase, bool upright)
                {
                    foreach (var far in new[] { false, true })
                    {
                        using var path = new SKPathBuilder();
                        for (var t = -3.2; t <= (upright ? 91.2 : 66.2); t += .25)
                        {
                            var side = 2.1 + Math.Sin(t * Math.PI / 4.4 + phase) * 1.15;
                            if (far) side = (upright ? 63 : 88) - side;
                            var (x, y) = upright ? (side, t) : (t, side);
                            if (t <= -3.2) path.MoveTo((float)x, (float)y); else path.LineTo((float)x, (float)y);
                        }
                        using var shape = path.Detach();
                        using (var edge = Pen.Line(Hex(0x0E0D0D), 1.15)) b.Canvas.DrawPath(shape, edge);
                        b.GroundLine(shape, .7, c => Mix(c, Hex(0xD8D0C0), .4));
                    }
                }
            },
            b =>
            {
                foreach (var box in new[] { b.Layout.Text, b.Layout.Title, b.Layout.Type }) b.Box(box, .4, Hex(0x26211F), Hex(0xB9B2A4), .35);
                b.Outline(b.Layout.Art, 0, Hex(0xB9B2A4), .35);
            });

        yield return new ThemedFrame("wanted", "Wanted poster", c => Framed(Hex(0x2A1A0C), Hex(0x2A1A0C)) with
        {
            Title = R(4.6, 11.4, 53.8, 6.2), RealName = R(8, 17.6, 0, 3.1), Art = R(8.5, 18.6, 46, 31.4), CentreTitle = false, StatsBox = (Hex(0xE8D3A2), Brown, Hex(0x2A1A0C)),
        },
            b =>
            {
                Old(b, Hex(0xE3CC98), Hex(0x8A5F2B));
                b.Fade(Bleed, 0, (0, -3), (0, 91), Brown.WithAlpha(110), Brown.WithAlpha(0), Brown.WithAlpha(0), Brown.WithAlpha(120));
                b.Outline(R(2.6, 2.6, 57.8, 82.8), 0, Hex(0x2A1A0C), .7);
                b.Outline(R(3.6, 3.6, 55.8, 80.8), 0, Hex(0x2A1A0C), .2);
                const string word = "W A N T E D";
                var width = Pen.Measure(TextRole.Title, word, 6);
                Pen.Text(b.Canvas, TextRole.Title, word, 31.5 - width / 2, 9.9, 6, Hex(0x2A1A0C));
                b.Box(b.Layout.Art.Inflate(.6), 0, Hex(0x2A1A0C));
                foreach (var x in new[] { 1.4, 61.6 }) foreach (var y in new[] { 1.4, 86.6 }) { b.Dot(x, y, .8, Hex(0x3B3B40)); b.Dot(x - .2, y - .2, .35, Hex(0xC9CCD2)); }
            },
            b =>
            {
                b.Line(Hex(0x2A1A0C), .25, (6, b.Layout.Title.Bottom), (57, b.Layout.Title.Bottom));
                b.Ground(R(5, b.Layout.Type.Y + .4, 53, b.Layout.Type.Height - .8), 0, strength: 70);
                b.Line(Hex(0x2A1A0C), .4, (5, b.Layout.Type.Y + .3), (58, b.Layout.Type.Y + .3));
                b.Line(Hex(0x2A1A0C), .4, (5, b.Layout.Type.Bottom - .3), (58, b.Layout.Type.Bottom - .3));
            });
    }

    private static IEnumerable<IFrameStyle> Playful()
    {
        yield return new ThemedFrame("comic", "Comic book", c => Full(Ink) with { Art = R(2.4, 2.4, 58.2, 83.2), StatsBox = (Hex(0xFFE24A), Ink, Ink), SmallPrintInk = Ink, SmallPrint = R(4.6, 79.7, 38, 4.8) },
            b => b.Fill(Bleed, Hex(0xFBFAF4)),
            b =>
            {
                using var art = Round(b.Layout.Art, 0);
                b.Within(art, true, () =>
                {
                    for (var row = 0; row < 14; row++) // printed dots, thinning out as they rise
                        for (var x = 2.4 + row % 2 * .8; x < 61; x += 1.6)
                            b.Dot(x, 85.4 - row * 1.4, .75 - row * .05, b.Colours.Ground.WithAlpha(200));
                });
                b.Box(R(3.9, 79.5, 27, 5), 0, Hex(0xFBFAF4), Ink, .25);
                b.Outline(b.Layout.Art, 0, Ink, .9);
                if (b.Layout.HasText) b.Box(b.Layout.Text, 0, White, Ink, .6);
                var title = b.Layout.Title;
                b.Polygon(Ink, null, 0, (title.X + .8, title.Y + .8), (title.Right + .8, title.Y + .5), (title.Right + .5, title.Bottom + .8), (title.X + 1, title.Bottom + .8));
                b.Polygon(Hex(0xFFE24A), Ink, .6, (title.X - .4, title.Y), (title.Right, title.Y - .5), (title.Right - .3, title.Bottom), (title.X, title.Bottom));
                b.Ground(b.Layout.Type, 0, c => Mix(c, White, .55));
                b.Outline(b.Layout.Type, 0, Ink, .6);
            });

        yield return new ThemedFrame("blueprint", "Blueprint", c => Framed(Hex(0xEAF4FF), Hex(0xBFD9F2)) with { StatsBox = (Hex(0x143E73), Hex(0xEAF4FF), White) },
            b =>
            {
                b.Fill(Bleed, Hex(0x174A87));
                for (var i = -3; i <= 91; i++)
                {
                    var faint = Hex(0xBFD9F2).WithAlpha((byte)(i % 5 == 0 ? 85 : 35));
                    b.Line(faint, .1, (Bleed.X, i), (Bleed.Right, i));
                    if (i <= 66) b.Line(faint, .1, (i, Bleed.Y), (i, Bleed.Bottom));
                }
                b.Outline(R(2, 2, 59, 84), 0, Hex(0xEAF4FF), .4);
                var art = b.Layout.Art;
                b.Outline(art.Inflate(.35), 0, Hex(0xEAF4FF), .3);
                b.Line(Hex(0xEAF4FF), .2, (2.9, art.Y), (2.9, art.Bottom)); // a measured side, like a drawing
                foreach (var y in new[] { art.Y, art.Bottom }) b.Line(Hex(0xEAF4FF), .2, (2.3, y), (3.5, y));
            },
            b =>
            {
                foreach (var box in new[] { b.Layout.Title, b.Layout.Type, b.Layout.Text }) b.Box(box, 0, Hex(0x143E73).WithAlpha(235), Hex(0xEAF4FF), .25);
                using var under = Pen.Polygon((b.Layout.Type.X, b.Layout.Type.Bottom), (b.Layout.Type.Right, b.Layout.Type.Bottom));
                b.GroundLine(under, .7, Bright);
            });

        yield return new ThemedFrame("rulebook", "Old rulebook", c => Framed(Ink, White) with { TitleInk = White, StatsBox = (Hex(0xF7EFD9), Ink, Ink) },
            b =>
            {
                b.Ground(Bleed, 0, c => Mix(c, Black, .08));
                b.Grain(Bleed, 0, Black, .14, .8, .8);
                b.Polygon(Hex(0xF2B632), null, 0, (Bleed.X, Bleed.Y), (22, Bleed.Y), (Bleed.X, 22)); // the sash across the corner
                b.Outline(R(2.2, 2.2, 58.6, 83.6), 0, White, .35);
                b.Box(b.Layout.Art.Inflate(.7), 0, White);
            },
            b =>
            {
                b.Fill(b.Layout.Title, Ink);
                b.Fill(b.Layout.Type, Ink);
                b.Box(b.Layout.Text, 0, Hex(0xF7EFD9), Ink);
            });

        yield return new ThemedFrame("terminal", "Old terminal", c => Framed(Hex(0x7CFFB0), Hex(0x5FD394)) with { StatsBox = (Hex(0x06180F), Hex(0x7CFFB0), Hex(0x7CFFB0)), ArtCorner = 1.5 },
            b =>
            {
                b.Fade(Bleed, 0, (0, 0), (63, 88), Hex(0x5B5F55), Hex(0x33362F), Hex(0x24261F));
                b.Grain(Bleed, 0, Black, .3, .7, .7);
                b.Box(R(2.2, 2.2, 58.6, 83.6), 3.5, Hex(0x06180F), Hex(0x15160F), .8);
                b.Fade(R(2.6, 2.6, 57.8, 82.8), 3.2, (0, 0), (0, 88), Hex(0x0F3A24), Hex(0x06180F), Hex(0x0F3A24));
            },
            b =>
            {
                var green = Hex(0x7CFFB0);
                b.Fill(b.Layout.Art, Hex(0x1FBF6A).WithAlpha(38));
                using (var screen = Round(R(2.6, 2.6, 57.8, 82.8), 3.2))
                    b.Within(screen, true, () => { for (var y = 2.6; y < 85.4; y += .6) b.Line(Black.WithAlpha(60), .14, (2.6, y), (60.4, y)); });
                foreach (var box in new[] { b.Layout.Title, b.Layout.Type, b.Layout.Text, b.Layout.Art })
                {
                    if (box != b.Layout.Art) b.Fill(box, Hex(0x06180F).WithAlpha(170));
                    using var edge = Round(box, .3);
                    b.Glow(edge, Hex(0x2ED37E), .18, .4);
                }
                b.Ground(R(b.Layout.Type.Right - 4.6, b.Layout.Type.CentreY - 1.1, 3.4, 2.2), .3); // shows the card's colour
                b.Outline(R(b.Layout.Type.Right - 4.6, b.Layout.Type.CentreY - 1.1, 3.4, 2.2), .3, green, .2);
            });

        yield return new ThemedFrame("dossier", "Secret file", c => Usual(Ink, Ink) with { Art = R(7, 11.6, 49, 37.2), StatsBox = (White, Ink, Ink), SmallPrint = R(5.4, 80.8, 40, 4.8) },
            b =>
            {
                b.Fill(Bleed, Hex(0xD3B06C));
                b.Grain(Bleed, 0, Hex(0x8A6A33), .22, .5, .5);
                b.Ground(R(Bleed.X, Bleed.Y, 30, 6.2), 1.5); // the folder's tab
                b.Box(R(2.6, 3.2, 57.8, 82.6), .4, Hex(0xFAF8F2), Hex(0xA98A50), .2);
                b.Box(b.Layout.Art.Inflate(1.3) with { Height = b.Layout.Art.Height + 1.7 }, 0, White, Hex(0xB9B4A8), .2);
            },
            b =>
            {
                b.Line(Ink, .3, (5, b.Layout.Title.Bottom - .3), (58, b.Layout.Title.Bottom - .3));
                b.Ground(R(3.9, b.Layout.Type.Y + .4, 55.2, 4.8), 0, c => Mix(c, White, .6));
                for (var y = b.Layout.Text.Y + 3.7; y < b.Layout.Text.Bottom; y += 3.7) b.Line(Hex(0x9FB6CC).WithAlpha(90), .12, (5, y), (58, y));
            });

        yield return new ThemedFrame("sticker", "Playtest sticker", c => Usual(Ink, White) with { Art = Brush.Bleed, ShrinkTextTo = 8, Title = R(5, 5.6, 53, 6.4), RealName = R(9, 12, 0, 3.2), Type = R(5, 49.9, 53, 5.6), Text = R(5, 56, 53, 22.6) },
            b => b.Ground(Bleed, 0),
            b =>
            {
                Shade(b, Black, 200);
                Stuck(b.Layout.Title, -.5);
                var words = b.Layout.HasText ? b.Layout.Type with { Height = b.Layout.Text.Bottom - b.Layout.Type.Y } : b.Layout.Type;
                Stuck(words, .4);
                using var tab = Round(R(words.X - .3, words.Y, 1, words.Height), 0);
                b.GroundLine(tab, .8);

                // A white label with a soft shadow, put on slightly crooked.
                void Stuck(RectMm a, double turn)
                {
                    using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, .7f);
                    using var shadow = Pen.Fill(SKColors.Black.WithAlpha(130));
                    shadow.MaskFilter = blur;
                    var label = a.Inflate(.7);
                    b.Canvas.Save();
                    b.Canvas.RotateDegrees((float)turn, (float)a.CentreX, (float)a.CentreY);
                    b.Canvas.DrawRect((label with { X = label.X + .4, Y = label.Y + .6 }).ToSkia(), shadow);
                    b.Box(label, .8, Hex(0xFCFCFA));
                    b.Canvas.Restore();
                }
            });
    }
}

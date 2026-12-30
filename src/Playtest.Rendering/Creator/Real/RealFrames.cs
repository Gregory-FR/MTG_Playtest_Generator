using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

// Every position was measured from the pictures themselves and from scans of printed cards.
internal static partial class RealFrames
{
    private const string Folder = "img/frames/", M15 = Folder + "m15/", New = M15 + "new/";
    private const string Plus = Folder + "planeswalker/planeswalkerPlus.png", Minus = Folder + "planeswalker/planeswalkerMinus.png",
        Zero = Folder + "planeswalker/planeswalkerNeutral.png", Chapter = Folder + "saga/sagaChapter.png", Divider = Folder + "saga/sagaDivider.png";
    private const double Bleed = ArtGeometry.MpcBleedMm;
    private static readonly SKColor Ink = SKColors.Black, White = SKColors.White;

    private static readonly Lettering Modern = new()
    {
        Title = TextRole.Beleren, Type = TextRole.Beleren, Stats = TextRole.Beleren, Rules = TextRole.Plantin, Italic = TextRole.PlantinItalic, SmallPrint = TextRole.Gotham,
        TitleSize = 3.3, TypeSize = 2.72, StatsSize = 3.3, CostSize = 3.2, CostInset = .85, HasCostShadow = true,
        Inset = .95, TextInset = .8, RowGap = 2.1, LineHeight = .985, ParagraphGap = .36, SymbolSize = .82, HasCurlyQuotes = true,
    };

    private static readonly Lettering Old = Modern with
    {
        Title = TextRole.Medieval, Type = TextRole.Plantin, Stats = TextRole.Plantin, SmallPrint = TextRole.Plantin,
        TitleSize = 3.55, TypeSize = 3.05, StatsSize = 4.3, HasCostShadow = false, CostInset = 0, Inset = .9, ArtistBefore = "Illus. ",
        Shadow = (new SKColor(0, 0, 0, 200), .13, .13),
    };

    private static readonly FrameLayout Standard = new()
    {
        Title = new(4.05, 4.17, 54.9, 5.2),
        RealName = new(5, 9.6, 30, 3),
        Type = new(4.25, 49.5, 54.6, 5.2),
        Text = new(4.6, 55.2, 53.8, 25.2),
        Stats = new(48.9, 78.6, 10.6, 4.9),
        SmallPrint = new(4, 82.2, 40, 4.6),
        Art = new(4.6, 9.7, 53.8, 39.4),
        BoxInk = Ink,
        SmallPrintInk = White,
        MaxTextSize = 3.1,
        Letters = Modern,
    };

    private static readonly NameStrip Strip = new(c => $"{M15}nickname/m15NicknameTitle{c.ToUpperInvariant()}.png",
        new(3.11, 3.56, 56.79, 9.27), new(5.1, 9.2, 52.8, 3.7), new(8.8, 9.9, 45.4, 2.25));

    private static readonly NameStrip WalkerStrip = new(c => $"{Folder}planeswalker/nickname/planeswalkerNicknameFrame{c.ToUpperInvariant()}.png",
        new(0, 0, 63, 88), new(5.1, 8.05, 52.8, 3.8), new(8.8, 8.85, 45.4, 2.25));

    private static RealPlan M15Style(string id, string name, string folder) => new(id, name, c => $"{New}{folder}{c}.png", Standard)
    {
        Pinline = New + "pinline.png", Rules = New + "rules.png", Outer = New + "frame.png",
        Corner = c => $"{M15}regular/m15PT{c.ToUpperInvariant()}.png", CornerArea = new(47.86, 78.22, 11.82, 6.44),
        Crown = c => $"{M15}crowns/new/{c}.png", HasBlackBehindCrown = true, HasFlavorLine = true,
        NameStrip = Strip, NameCrown = c => $"{M15}nickname/m15NicknameCrown{c.ToUpperInvariant()}.png",
    };

    private static readonly FrameLayout OnGround = Standard with
    {
        Title = new(5.9, 3.5, 50.6, 4.6),
        RealName = new(8, 8.9, 30, 3),
        Type = new(5.9, 48.2, 50.6, 4),
        Art = new(7.4, 8.6, 48.6, 39.4),
        Text = new(7.9, 53.2, 47.2, 23.8),
        Stats = new(47.6, 78.1, 11.4, 4.8),
        SmallPrint = new(6.6, 78.5, 38, 4.6),
        TitleInk = White,
        StatsBox = (White, White, White),
        MaxTextSize = 2.95,
        Letters = Old,
    };

    private static readonly IReadOnlyList<RealPlan> Usual =
    [
        M15Style("real-modern", "Modern", ""),
        M15Style("real-extended", "Extended art", "extended/") with
        {
            Pinline = New + "extended/pinline.png", Outer = null, HasCrownLegs = false,
            Layout = Standard with { Art = new(-Bleed, 7.5, 63 + 2 * Bleed, 48.5), TitleInk = Ink, TypeInk = White },
        },
        new("real-borderless", "Borderless", c => $"{M15}borderless/m15GenericShowcaseFrame{c.ToUpperInvariant()}.png", Standard with
        {
            Art = BehindTitle, ArtRunsTo = 83, BoxInk = White, StatsBox = (White, White, White),
        })
        {
            Corner = c => $"{M15}borderless/pt/{c}.png", CornerArea = new(48.2, 78.3, 11.5, 5.87), HasFlavorLine = true, IsFullArt = true, NameStrip = Strip,
        },
        M15Style("real-fullart", "Full art", "fullart/") with
        {
            IsFullArt = true,
            Layout = Standard with { Art = new(4.6, 9.7, 53.8, 71.7), BoxInk = White, TitleInk = Ink, TypeInk = White, StatsBox = (White, White, Ink) },
        },
        M15Style("real-universes", "Universes Beyond", "ub/") with
        {
            Corner = c => $"{M15}ub/pt/{c}.png", CornerArea = new(47.8, 78.3, 11.85, 6.47), Crown = c => $"{M15}ub/crowns/new/{c}.png", NameCrown = null,
        },
        M15Style("real-nyx", "Starfield (Nyx)", "nyx/"),
        M15Style("real-snow", "Snow", "snow/"),
        new("real-neon", "Neon Dynasty", c => $"{Folder}neo/neon/{c}.png", Standard with
        {
            Art = new(-Bleed, 3.4, 63 + 2 * Bleed, 47.4), BoxInk = White, StatsBox = (White, White, White),
            Text = new(5.2, 55.4, 52.6, 23.6), Type = new(4.25, 50, 54.6, 4.6), Title = new(4.05, 4.4, 54.9, 5.2),
        })
        {
            Corner = c => $"{Folder}neo/neon/pt/{c}.png", CornerArea = new(48.4, 78, 12, 5.7), NameStrip = Strip,
        },
        new("real-2003", "2003", c => $"{Folder}8th/{(c is ['l', var colour] ? $"{colour}l" : c)}.png", Standard with
        {
            Title = new(4.1, 5, 54, 4.9),
            RealName = new(5.4, 10.4, 30, 3),
            Type = new(4.3, 49.5, 53.6, 4.8),
            Art = new(5.4, 10.5, 52.2, 38.5),
            Text = new(5.4, 54.8, 52.2, 24.4),
            Stats = new(46.6, 78.9, 11.2, 4.7),
            SmallPrint = new(5.2, 79.9, 38, 4.6),
            SmallPrintInk = Ink,
            MaxTextSize = 2.95,
            Letters = Modern with { Title = TextRole.Matrix, Type = TextRole.Matrix, Stats = TextRole.Matrix, SmallPrint = TextRole.Matrix, TitleSize = 3.9, TypeSize = 3.2, StatsSize = 4.1, HasCostShadow = false, Inset = 1.3 },
        })
        {
            HasDarkSides = c => c is "b" or "l" or "a",
            Pinline = Folder + "8th/pinline.png", Rules = Folder + "8th/rules.png", Outer = Folder + "8th/frame.png",
            Corner = c => $"{Folder}8th/pt/{c}.png", CornerArea = new(44.9, 78.3, 13.52, 7.38),
        },
        new("real-1997", "1997", c => $"{Folder}seventh/regular/{(c is ['l', var colour] ? $"{colour}l" : c)}.png", OnGround with { SmallPrintInk = White }),
        new("real-1993", "1993", c => c == "m" ? Folder + "old/legends/m.png" : $"{Folder}old/abu/{(c is ['l', var colour] ? $"{colour}l" : c)}.png", OnGround with
        {
            Title = new(3.4, 3.7, 54.2, 4.6),
            TitleInk = new(0xD2, 0xCE, 0xC8),
            Letters = Old with { TitleSize = 3.3, Inset = 1.4 },
            SmallPrint = new(6.6, 79.3, 38, 4.6),
            Art = new(7.4, 9, 48.2, 39.1),
            Type = new(5.9, 48.4, 50.6, 4) }),
        new("real-planeswalker", "Planeswalker", c => $"{Folder}planeswalker/regular/planeswalkerFrame{c.ToUpperInvariant()}.png", Standard with
        {
            Title = new(4.05, 2.85, 54.9, 5.2),
            RealName = new(5, 8.6, 30, 3),
            Type = new(4.25, 48.9, 54.6, 5.2),
            Art = new(4, 8.3, 55, 41),
            Text = new(3, 55, 55.2, 25.4),
            Stats = new(50.6, 77.4, 9.2, 5.2),
            StatsBox = (White, White, White),
            Badges = BadgeKind.Loyalty,
            MaxTextSize = 2.9,
            Letters = Modern with { BadgeWidth = 7.9, Inset = .7, TextInset = .3, RowGap = .7, BadgeHeight = 4.9 },
        })
        {
            OnlyFor = FrameStyleIds.Planeswalker, NameStrip = WalkerStrip, Extras = [Plus, Minus, Zero], DrawRow = LoyaltyRow,
            DrawBand = LoyaltyBand, RowsMask = Folder + "planeswalker/planeswalkerMaskText.png",
        },
        new("real-saga", "Saga", c => $"{Folder}saga/regular/{(c == "l" ? "l" : $"sagaFrame{c.ToUpperInvariant()}")}.png", Standard with
        {
            Type = new(4.25, 73.9, 54.6, 5.2),
            Art = new(31.2, 9.5, 27.2, 64.4),
            Text = new(4.9, 10, 26.5, 63.4),
            Badges = BadgeKind.Chapter,
            Stats = new(48.9, 78.6, 10.6, 4.9),
            Letters = Modern with { BadgeWidth = 2.7, Inset = .8, LineHeight = 1.02 },
            MaxTextSize = 2.6,
        })
        {
            OnlyFor = FrameStyleIds.Saga, NameStrip = Strip, Extras = [Chapter, Divider], DrawRow = ChapterRow,
            Corner = c => $"{M15}regular/m15PT{c.ToUpperInvariant()}.png", CornerArea = new(47.86, 78.22, 11.82, 6.44),
        },
        new("real-token", "Token", c => $"{Folder}token/m15/regular/{c}.png", Standard with
        {
            CentreTitle = true,
            TitleInk = new(0xF3, 0xE6, 0xB8),
            TypeInk = Ink,
            Type = new(4.25, 56.9, 54.6, 5.2),
            Art = new(4.5, 10.6, 54, 46.2),
            Text = new(4.6, 62.4, 53.8, 18.2),
            Letters = Modern with { Title = TextRole.BelerenCaps, TitleSize = 3.6 },
        })
        {
            OnlyFor = FrameStyleIds.Token, NameStrip = Strip, HasFlavorLine = true,
            Corner = c => $"{M15}regular/m15PT{c.ToUpperInvariant()}.png", CornerArea = new(47.86, 78.22, 11.82, 6.44),
        },
    ];

    internal static IReadOnlyList<RealPlan> Plans { get; } = [.. Usual, .. Showcases().Select(p => p with { IsShowcase = p.OnlyFor is null })];

    // In the order to offer them.
    public static IReadOnlyList<IFrameStyle> All(FrameParts parts) => [.. Plans.Select(p => new RealFrame(p, parts))];

    // Every other band is darker.
    private static void LoyaltyBand(RowDrawing r)
    {
        const double left = 7, right = 59, bottom = 81;
        var top = r.Layout.Text.Y - .5;
        var from = r.Index == 0 ? top : r.Area.Y - r.Layout.Letters.RowGap / 2;
        var to = r.IsLast ? bottom : r.Area.Bottom + r.Layout.Letters.RowGap / 2;
        using var band = Pen.Fill(r.Index % 2 == 0 ? new SKColor(0xF2, 0xF1, 0xF4) : new SKColor(0xD6, 0xD7, 0xDB));
        r.Canvas.DrawRect(new RectMm(left, from, right - left, to - from).ToSkia(), band);
    }

    private static void LoyaltyRow(RowDrawing r)
    {
        if (r.Row.Badge is not { } cost) return;
        var picture = r.Parts.Picture(cost[0] switch { '+' => Plus, '−' => Minus, _ => Zero });
        const double width = 9.1;
        var scale = width / picture.Width;
        var area = new RectMm(2.3, r.Area.CentreY - picture.Height * scale / 2, width, picture.Height * scale);
        r.Canvas.DrawImage(picture, area.ToSkia(), CustomCardRenderer.Shrinking);
        Centre(r, cost, TextRole.Beleren, 2.5, 6.35, area.CentreY - (cost[0] == '−' ? .5 : .15), White);
    }

    private static void ChapterRow(RowDrawing r)
    {
        if (r.Index > 0)
        {
            var line = r.Parts.Picture(Divider);
            r.Canvas.DrawImage(line, new RectMm(7.2, r.Area.Y - r.Layout.Letters.RowGap / 2 - .15, 24, .35).ToSkia(), CustomCardRenderer.Shrinking);
        }
        if (r.Row.Badge is not { } badge) return;
        var chapters = badge.Split(',', StringSplitOptions.TrimEntries);
        const double width = 4.6, height = 5.15, step = 6.2;
        for (var i = 0; i < chapters.Length; i++)
        {
            var y = r.Area.CentreY + (i - (chapters.Length - 1) / 2.0) * step;
            r.Canvas.DrawImage(r.Parts.Picture(Chapter), new RectMm(4.95 - width / 2, y - height / 2, width, height).ToSkia(), CustomCardRenderer.Shrinking);
            Centre(r, chapters[i], TextRole.Plantin, 2.9, 4.95, y, Ink);
        }
    }

    private static void Centre(RowDrawing r, string text, TextRole role, double size, double x, double y, SKColor ink) =>
        Pen.Text(r.Canvas, role, text, x - Pen.Measure(role, text, size) / 2, y + size * Pen.CapHeight / 2, size, ink);
}

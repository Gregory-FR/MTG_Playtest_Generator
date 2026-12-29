using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>The special frames of single sets, and more kinds of planeswalker, saga and token.</summary>
internal static partial class RealFrames
{
    /// <summary>For art behind everything: down to the text box, where it carries on in <see cref="FrameLayout.ArtRunsTo"/>.</summary>
    private static RectMm BehindTitle => new(-Bleed, -Bleed, 63 + 2 * Bleed, 57 + Bleed);

    /// <summary>A crown given by how wide and high its picture is, in the middle of the card.</summary>
    private static RectMm Crown(double y, double width, double height) => new((63 - width) / 2, y, width, height);

    private static string Up(string letter) => letter.ToUpperInvariant();

    /// <summary>White writing in every box.</summary>
    private static FrameLayout InWhite(FrameLayout layout) => layout with { BoxInk = White, StatsBox = (White, White, White) };

    private static RealPlan Showcase(string id, string name, string folder, FrameLayout? layout = null, TwoColours two = TwoColours.HalvesWithGoldBars) =>
        new(id, name, c => $"{Folder}{folder}{c}.png", layout ?? Standard) { TwoColours = two, HasFlavorLine = true };

    private static IEnumerable<RealPlan> Showcases()
    {
        var wide = Standard with { Art = new(2, 9, 59, 40.5), ArtRunsTo = 82 };
        var veiled = InWhite(Standard) with { ArtRunsTo = 82 };
        var typed = Modern with { Rules = TextRole.Typewriter, Italic = TextRole.Typewriter, LineHeight = 1.12 };

        yield return Showcase("real-etched", "Foil etched", "etched/regular/", InWhite(Standard)) with
        {
            Corner = c => $"{Folder}etched/regular/pt/{c}.png", CornerArea = new(47.86, 78.22, 11.97, 6.55),
            Crown = c => $"{Folder}etched/regular/crowns/{c}.png", CrownArea = Crown(1.65, 59.14, 8.11), HasFlavorLine = false,
        };
        yield return Showcase("real-shifted", "Planar Chaos", "8th/colorshifted/", null, TwoColours.Gold) with
        {
            Layout = Usual.First(p => p.Id == "real-2003").Layout with { TitleInk = White, StatsBox = (White, White, White) },
            Corner = c => $"{M15}colorshifted/{c}pt.png", CornerArea = new(44.9, 78.3, 13.52, 7.38), HasFlavorLine = false,
        };
        yield return new("real-future", "Future Sight", c => $"{Folder}future/regular/futureFrame{Up(c)}.png", Standard with
        {
            Title = new(9.6, 4.6, 48, 4.9),
            RealName = new(11, 9.8, 30, 3),
            Type = new(5.6, 49.4, 50, 5),
            Art = new(4.5, 9.5, 56.5, 44.5),
            Text = new(5.3, 56, 51.8, 22.6),
            Stats = new(47.9, 78.7, 10.4, 4.9),
            SmallPrint = new(6.5, 80.2, 38, 4.6),
            SmallPrintInk = Ink,
            CostSpots = [(9.6, 14.5), (7.4, 20.1), (6.5, 25.9), (6.7, 31.7), (7.9, 37.4), (10.2, 42.8)],
            Letters = Modern with { Title = TextRole.Matrix, Type = TextRole.Matrix, Stats = TextRole.Matrix, SmallPrint = TextRole.Matrix, TitleSize = 3.9, TypeSize = 3.2, StatsSize = 4.1, HasCostShadow = false, Inset = 1.1, CostSize = 3.8 },
        })
        {
            Corner = c => $"{Folder}future/regular/futurePT{Up(c)}.png", CornerArea = new(47.7, 78.2, 10.9, 6.8), SymbolSpot = new(55.4, 50.1, 3.6, 3.6),
        };
        yield return new("real-fourth", "Fourth Edition (white border)", c => $"{Folder}old/fourth/{c}.png", OnGround with
        {
            Title = new(5.1, 2.9, 52.6, 4.6),
            RealName = new(8, 7.8, 30, 3),
            Type = new(5.1, 48.2, 52, 4),
            Art = new(5.8, 7.1, 51.2, 41.3),
            Text = new(7.2, 53.2, 48.8, 24.8),
            Stats = new(47.6, 79.2, 11.4, 4.8),
            SmallPrint = new(5.8, 79.3, 38, 4.6),
        });
        yield return Showcase("real-devoid", "Devoid", "m15/devoid/", wide with { Art = new(2, 2, 59, 47.5) }) with
        {
            Frame = c => $"{M15}devoid/m15DevoidFrame{Up(c)}.png",
            Corner = _ => M15 + "devoid/m15DevoidPT.png", CornerArea = new(47.86, 78.22, 11.82, 6.46),
        };
        yield return Showcase("real-expedition", "Zendikar expedition", "expedition/bfz/", Standard with
        {
            Type = new(4.25, 71.9, 54.6, 5.2), Text = new(4.8, 52.2, 53.4, 19.4), Art = new(3.8, 9.3, 55.4, 42.9), ArtRunsTo = 72,
        }, TwoColours.Gold) with
        {
            Frame = c => $"{Folder}expedition/bfz/expeditionFrame{Up(c is ['l', var colour] ? $"{colour}" : c)}.png",
            Pinline = Folder + "expedition/bfz/expeditionMaskPinline.png",
        };
        yield return Showcase("real-expedition-new", "Zendikar Rising expedition", "expedition/znr/", Standard with
        {
            Type = new(4.25, 71.9, 54.6, 5.2), Text = new(4.8, 49.6, 53.4, 21.8), Art = new(2, 9, 59, 42), ArtRunsTo = 73,
        }, TwoColours.Gold) with
        {
            Frame = c => $"{Folder}expedition/znr/expeditionNewFrame{Up(c is ['l', var colour] ? $"{colour}" : c)}.png",
            Pinline = Folder + "expedition/znr/expeditionNewMaskPinline.png",
        };
        yield return Showcase("real-invention", "Kaladesh", "m15/invention/mul/", wide, TwoColours.Halves) with
        {
            Corner = _ => M15 + "invention/inventionPT.png", CornerArea = new(47.86, 78.22, 11.82, 6.46),
        };
        yield return Showcase("real-invocation", "Amonkhet", "invocation/mul/", InWhite(Standard) with
        {
            Title = new(4.6, 3.7, 53.4, 5.2), RealName = new(6, 9.1, 30, 3), Type = new(4.6, 49.4, 53.4, 5), Text = new(6.4, 56, 47.6, 24), Art = new(5.5, 11.5, 52, 37.5), Stats = new(53.2, 73.6, 4.9, 6.9), HasStackedStats = true, StatsBox = (White, White, Ink), BoxInk = Ink, TitleInk = Ink, Letters = Modern with { StatsSize = 2.9 },
        }) with { Corner = _ => Folder + "invocation/mul/pt.png", CornerArea = new(54.2, 72.9, 2.9, 8.3) };
        yield return Showcase("real-core21", "Core Set 2021", "m15/m21/", null, TwoColours.Gold) with
        {
            WhiteTitlesOn = "ubrg",
            Frame = c => $"{M15}m21/m15M21Frame{Up(c is ['l', var colour] ? $"{colour}l" : c)}.png",
            Corner = c => $"{M15}m21/m15M21PT{Up(c)}.png", CornerArea = new(47.86, 78.22, 11.84, 6.47),
        };
        yield return Showcase("real-zendikar", "Zendikar Rising", "m15/zendikarRising/", InWhite(wide) with { TitleInk = Ink, StatsBox = (White, White, Ink) }) with
        {
            WhiteTitlesOn = "burg",
            Frame = c => $"{M15}zendikarRising/m15ZendikarRisingFrame{Up(c)}.png",
            Corner = c => c is "u" or "r" or "g" ? $"{Folder}etched/regular/pt/{c}.png" : $"{M15}zendikarRising/m15ZendikarRisingPT{Up(c)}.png", CornerArea = new(47.86, 78.22, 11.84, 6.47),
            Crown = c => $"{M15}zendikarRising/m15ZendikarRisingCrown{Up(c)}.png", CrownArea = Crown(2, 59.3, 10.29),
        };
        yield return Showcase("real-theros", "Theros constellation", "m15/nyxShowcase/", veiled, TwoColours.Halves) with
        {
            Corner = c => $"{M15}borderless/pt/{c}.png", CornerArea = new(48.2, 78.3, 11.5, 5.87),
            Crown = c => $"{M15}crowns/new/{c}.png", HasBlackBehindCrown = true,
        };
        yield return Showcase("real-crystal", "Ikoria crystal", "crystal/", veiled with { Art = BehindTitle }, TwoColours.Halves) with
        {
            Corner = _ => Folder + "crystal/pt/c.png", CornerArea = new(48.2, 77.5, 12.35, 7.14),
            Crown = c => $"{Folder}crystal/crowns/{c}.png", CrownArea = Crown(0, 63, 4.49),
        };
        yield return Showcase("real-kaldheim", "Kaldheim", "kaldheim/nonleg/", Standard with { TitleInk = White, Type = new(4.25, 50.6, 54.6, 5), Text = new(4.8, 56.4, 53.4, 24), Art = new(5.5, 7.5, 52, 44) }, TwoColours.Halves) with
        {
            LegendFrame = c => $"{Folder}kaldheim/frame{Up(c)}.png",
            Corner = c => $"{Folder}kaldheim/pt{Up(c)}.png", CornerArea = new(47.8, 77.9, 12.1, 6.64),
        };
        yield return Showcase("real-archive", "Mystical Archive", "mysticalArchive/", Standard with { Art = new(-Bleed, 7, 63 + 2 * Bleed, 43) }, TwoColours.Gold) with
        {
            Pinline = Folder + "mysticalArchive/pinline.png", Margin = c => $"{Folder}mysticalArchive/margin/{c}.png",
            Corner = c => $"{Folder}mysticalArchive/pt/{c}.png", CornerArea = new(47.9, 78.2, 13.29, 6.68),
            Crown = c => $"{Folder}mysticalArchive/crowns/{c}.png", CrownArea = Crown(0, 63, 4.04),
        };
        yield return Showcase("real-sketch", "Modern Horizons 2 sketch", "mh2/") with
        {
            Corner = c => $"{Folder}mh2/{c}pt.png", CornerArea = new(47.2, 77.9, 12.85, 6.34),
            Crown = c => $"{Folder}mh2/crowns/{c}.png", CrownArea = Crown(0, 63, 16.42),
        };
        yield return Showcase("real-equinox", "Midnight Hunt werewolf", "m15/equinox/", Standard with { ArtRunsTo = 82, Text = new(5.6, 55.2, 51.8, 25.2) }, TwoColours.GoldWithHalvedText) with
        {
            HasPaleBoxes = true,
            Corner = c => $"{M15}equinox/pt/{c}.png", CornerArea = new(49.1, 77.7, 11, 6.05),
        };
        yield return Showcase("real-eternal", "Midnight Hunt eternal night", "m15/mid/", veiled, TwoColours.Halves) with
        {
            Corner = c => $"{M15}mid/{c}pt.png", CornerArea = new(47.86, 78.22, 11.84, 6.47),
            Crown = c => $"{Folder}doubleFeature/crowns/{c}.png", CrownArea = Crown(0, 63, 10.69),
        };
        yield return Showcase("real-fang", "Crimson Vow", "m15/fang/") with
        {
            Corner = c => $"{M15}fang/pt/{c}.png", CornerArea = new(47.9, 77.4, 12.85, 6.89),
            Crown = c => $"{M15}fang/crown/{c}.png", CrownArea = Crown(1.95, 52.79, 1.85),
        };
        yield return Showcase("real-double", "Double Feature", "doubleFeature/", InWhite(Standard), TwoColours.Halves) with
        {
            Corner = c => $"{Folder}doubleFeature/pt/{c}.png", CornerArea = new(48.8, 78.4, 11.06, 5.61),
            Crown = c => $"{Folder}doubleFeature/crowns/{c}.png", CrownArea = Crown(0, 63, 10.69),
        };
        yield return Showcase("real-ninja", "Neon Dynasty ninja", "neo/ninja/", InWhite(wide)) with
        {
            Corner = c => $"{Folder}neo/ninja/pt/{c}.png", CornerArea = new(48.4, 78.3, 12.35, 5.71),
            Crown = c => $"{Folder}neo/ninja/crown/{c}.png", CrownArea = Crown(1.7, 58.38, 2.86),
        };
        yield return Showcase("real-samurai", "Neon Dynasty samurai", "neo/samurai/", InWhite(wide) with { Title = new(4.05, 5.6, 54.9, 5.2), RealName = new(5, 11.2, 30, 3) }) with
        {
            Corner = c => $"{Folder}neo/samurai/pt/{c}.png", CornerArea = new(48.2, 78.1, 12.31, 5.96),
            Crown = c => $"{Folder}neo/samurai/crown/{c}.png", CrownArea = Crown(1.7, 59.35, 6.64),
        };
        yield return Showcase("real-gilded", "New Capenna gilded", "snc/gilded/colored/", InWhite(Standard)) with
        {
            Corner = _ => Folder + "snc/gilded/colored/pt.png", CornerArea = new(48.8, 78.2, 10.67, 5.63),
            Crown = c => $"{Folder}snc/gilded/colored/crowns/{c}.png", CrownArea = Crown(1.75, 56.7, 8.44),
        };
        yield return Showcase("real-deco", "New Capenna art deco", "snc/artDeco/", Standard with { Art = new(2, 8, 59, 42), TitleInk = White, TypeInk = White, StatsBox = (White, White, White) }) with
        {
            Corner = c => $"{Folder}snc/artDeco/pt/{c}.png", CornerArea = new(48.4, 78.4, 12.22, 5.12),
            Crown = c => $"{Folder}snc/artDeco/crowns/{c}.png", CrownArea = Crown(1.95, 59.47, 8.57),
        };
        yield return Showcase("real-skyscraper", "New Capenna skyscraper", "snc/skyscraper/", Standard with { TitleInk = White, TypeInk = Ink }) with
        {
            Frame = c => $"{Folder}snc/skyscraper/{(c switch { "l" => "c", ['l', var colour] => $"{colour}", _ => c })}.png", IsFor = f => RealLook.For(f).IsLand,
        };
        yield return Showcase("real-glass", "Dominaria stained glass", "dmu/stainedGlass/", InWhite(wide), TwoColours.GoldWithHalvedText) with
        {
            Corner = c => $"{Folder}dmu/stainedGlass/pt/{c}.png", CornerArea = new(48.7, 78.3, 11, 5.33),
            Crown = c => $"{Folder}dmu/stainedGlass/crowns/{c}.png", CrownArea = Crown(2.2, 48.7, 2.3),
        };
        yield return Showcase("real-oil", "Phyrexian oil", "m15/oilslick/", veiled with { Art = BehindTitle }, TwoColours.Halves) with
        {
            Frame = c => $"{M15}oilslick/m15OilSlickFrame{Up(c)}.png",
            Corner = c => $"{M15}oilslick/{c}pt.png", CornerArea = new(47.86, 78.22, 11.84, 6.47),
            Crown = c => $"{M15}oilslick/{c}Crown.png", CrownArea = new(0, 0, 63, 88),
        };
        yield return Showcase("real-praetor", "Phyrexian praetor", "m15/praetors/") with
        {
            Corner = c => $"{M15}praetors/{c}pt.png", CornerArea = new(47.1, 78.2, 13.61, 6.93),
            Crown = c => $"{M15}praetors/{c}Crown.png", CrownArea = Crown(0, 63, 4.2),
        };
        yield return Showcase("real-tarkir", "Tarkir dragon", "tarkir/", Standard with { TitleInk = Ink, BoxInk = White, StatsBox = (White, White, Ink) }) with
        {
            Corner = c => $"{Folder}tarkir/pt/{c}.png", CornerArea = new(48.8, 78, 11.47, 6.3),
            Crown = c => $"{Folder}tarkir/crowns/{c}.png", CrownArea = Crown(2, 48.09, 2.73),
        };
        yield return Showcase("real-ravnica", "Ravnica skyline", "ravnica/") with
        {
            Corner = c => $"{Folder}ravnica/pt/{c}.png", CornerArea = new(48.6, 78.1, 12.05, 6.09),
            Crown = c => $"{Folder}ravnica/crowns/{c}.png", CrownArea = Crown(0, 55.36, 3.82),
        };
        yield return Showcase("real-storybook", "Eldraine storybook", "storybook/mul/") with
        {
            Corner = c => $"{Folder}storybook/mul/pt/{c}.png", CornerArea = new(49, 78.3, 11.17, 5.63),
            Crown = c => $"{Folder}storybook/mul/crowns/{c}.png", CrownArea = Crown(1.8, 56.32, 3.07),
        };
        yield return Showcase("real-tales", "Enchanting Tales", "enchantingTales/", InWhite(wide) with { Art = new(-Bleed, 3, 63 + 2 * Bleed, 48), TitleInk = Ink, StatsBox = (White, White, Ink) }) with
        {
            Margin = c => $"{Folder}enchantingTales/margin/{c}.png",
            Corner = c => $"{Folder}enchantingTales/pt/{c}.png", CornerArea = new(46.4, 76.2, 15.64, 8.65),
        };
        yield return Showcase("real-ring", "The Ring", "lotr/", Standard with { TitleInk = White, StatsBox = (White, White, White), Art = new(5.5, 9.5, 52, 40.5) }) with
        {
            Margin = c => $"{Folder}lotr/margin/{c}.png",
            Corner = c => $"{Folder}lotr/pt/{c}.png", CornerArea = new(48.3, 78.4, 11.26, 5.63),
            Crown = c => $"{Folder}lotr/crown/{c}.png", CrownArea = Crown(0, 63, 11.42),
        };
        yield return Showcase("real-scroll", "Middle-earth scroll", "scroll/") with
        {
            Corner = c => $"{Folder}scroll/pt/{c}.png", CornerArea = new(46.8, 76.1, 13.63, 8.34),
            Crown = c => $"{Folder}scroll/crowns/{c}.png", CrownArea = Crown(1.65, 59.83, 2.19),
        };
        yield return Showcase("real-tardis", "Doctor Who TARDIS", "tardis/", InWhite(Standard) with
        {
            Type = new(4.25, 49.5, 50, 5.2), Letters = Modern with { Title = TextRole.GillSans, Type = TextRole.GillSans, Stats = TextRole.GillSans, HasCapitals = true },
        }) with
        {
            Corner = _ => Folder + "tardis/pt.png", CornerArea = new(47.7, 77.8, 12.56, 7.27),
            Crown = c => $"{Folder}tardis/crowns/{c}.png", CrownArea = Crown(1.95, 53.34, 18.9), SymbolSpot = new(54.6, 50.35, 3.6, 3.6),
        };
        yield return Showcase("real-coin", "Ixalan coin", "ixalanCoin/", InWhite(Standard) with { TitleInk = Ink }) with
        {
            WhiteTitlesOn = "burg",
            Corner = c => $"{Folder}ixalanCoin/pt/{c}.png", CornerArea = new(0, 0, 63, 88),
            Crown = c => $"{Folder}ixalanCoin/crown/{c}.png", CrownArea = new(0, 0, 63, 88),
        };
        yield return Showcase("real-dossier", "Karlov Manor dossier", "dossier/", Standard with { Letters = typed with { Inset = 1.4 }, Art = new(2.5, 10.5, 57, 38), MaxTextSize = 2.8, Text = new(5.2, 55.2, 52.6, 25.2) }, TwoColours.Gold) with
        {
            Corner = _ => Folder + "dossier/pt.png", CornerArea = new(48.2, 77.6, 12.29, 6.11),
            Crown = c => $"{Folder}dossier/crown/{c}.png", CrownArea = Crown(.2, 56.1, 13.13), HasFlavorLine = false,
        };
        yield return Showcase("real-vault", "The Big Score vault", "vault/", Standard with { Art = new(-Bleed, 7, 63 + 2 * Bleed, 43) }) with
        {
            Margin = c => $"{Folder}vault/margin/{c}.png",
            Corner = c => $"{Folder}vault/pt/{c}.png", CornerArea = new(48.9, 78.3, 10.88, 5.39),
            Crown = c => $"{Folder}vault/crown/{c}.png", CrownArea = Crown(0, 55.26, 1.88),
        };

        var walker = Usual.First(p => p.Id == "real-planeswalker");
        yield return walker with
        {
            Id = "real-planeswalker-borderless", IsFullArt = true, Name = "Borderless planeswalker", Frame = c => $"{Folder}planeswalker/borderless/{c}.png",
            Layout = walker.Layout with { Art = BehindTitle, ArtRunsTo = 83 },
        };
        var tall = walker with
        {
            Id = "real-planeswalker-tall", Name = "Tall planeswalker", Frame = c => $"{Folder}planeswalker/tall/planeswalkerTall{Up(c)}.png",
            Layout = walker.Layout with { Type = new(4.25, 43.4, 54.6, 5.2), Text = new(3, 49.4, 55.2, 31), Art = new(4, 8.3, 55, 35.5) },
            RowsMask = Folder + "planeswalker/tall/planeswalkerTallMaskRules.png",
        };
        yield return tall;
        yield return tall with
        {
            Id = "real-planeswalker-compleated", Name = "Compleated planeswalker", Frame = c => $"{Folder}planeswalker/compleated/planeswalkerCompleated{Up(c)}.png",
        };

        var saga = Usual.First(p => p.Id == "real-saga");
        yield return saga with { Id = "real-saga-nyx", Name = "Nyx saga", Frame = c => $"{Folder}saga/nyx/{c}.png" };
        yield return saga with
        {
            Id = "real-saga-universes", Name = "Universes Beyond saga", Frame = c => $"{Folder}saga/ub/{(c == "l" ? "l" : $"sagaFrame{Up(c)}")}.png",
            Corner = c => $"{M15}ub/pt/{c}.png", CornerArea = new(47.8, 78.3, 11.85, 6.47),
        };
        yield return saga with { Id = "real-saga-scroll", Name = "Middle-earth saga", Frame = c => $"{Folder}saga/ltr/{c}.png" };

        var token = Usual.First(p => p.Id == "real-token");
        yield return token with
        {
            Id = "real-token-art", IsFullArt = true, Name = "Full-art token", Frame = c => $"{Folder}token/textless-borderless/tokenFrame{Up(c)}Textless.png",
            Layout = token.Layout with { Art = new(-Bleed, -Bleed, 63 + 2 * Bleed, 76 + Bleed), ArtRunsTo = 88 + Bleed, HasPrintOnArt = true, TitleInk = Ink, Type = new(4.25, 72, 54.6, 5.2), HasText = false },
            IsFor = f => f.RulesText.Length == 0,
        };
        yield return token with
        {
            Id = "real-token-new", Name = "Token since 2020", Frame = c => $"{Folder}token/regular/tokenFrame{Up(c)}Regular.png",
            Layout = token.Layout with { Art = new(2, 2, 59, 54), ArtRunsTo = 82, TitleInk = Ink },
        };
        yield return token with
        {
            Id = "real-token-old", Name = "Old token", Frame = c => $"{Folder}token/old/{c}.png", Corner = null, HasFlavorLine = false,
            Layout = OnGround with { CentreTitle = true, Title = new(5.9, 4, 51, 4.6), Art = new(7, 9.4, 49, 45.6), Type = new(5.9, 55.6, 51, 4), Text = new(8.2, 61.2, 46.6, 14) },
        };
    }
}

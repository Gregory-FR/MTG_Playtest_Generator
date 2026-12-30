using Playtest.Core.Creator;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Rendering.Cards;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Creator.Frames;
using Playtest.Rendering.Creator.Real;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

public class CustomCardRendererTests
{
    private const double Bleed = ArtGeometry.MpcBleedMm;
    private const double PerMm = 10; // at 254 DPI

    private static readonly FrameStyles AllStyles = new(new FrameParts(new FakeFramePack()));

    private readonly FakeLibrary _library = new();
    private readonly CustomCardRenderer _renderer;

    public CustomCardRendererTests() => _renderer = new CustomCardRenderer(_library, new FakeFramePack());

    public static TheoryData<string> StyleIds => [.. AllStyles.All.Where(s => !s.Info.IsReal).Select(s => s.Info.Id)];

    private static CustomFace Full => new()
    {
        Name = "Stomping Ground", ManaCost = "{2}{G}{W/U}", TypeLine = "Creature — Beast", Colour = CardColour.Green, Artist = "Someone",
        RulesText = "Trample\n{T}: Add {G}. (It leaves your pool as the phase ends.)", FlavorText = "\"Ouch.\"", Power = "3", Toughness = "4",
    };

    private Task<DrawnCard> Draw(CustomFace face, double dpi = 254) => _renderer.DrawAsync(face, dpi, TestContext.Current.CancellationToken);

    private async Task<(DrawnCard Card, SKBitmap Pixels)> DrawPixels(CustomFace face, double dpi = 254)
    {
        var card = await Draw(face, dpi);
        return (card, SKBitmap.Decode(card.Png));
    }

    private static SKColor At(SKBitmap pixels, double x, double y) =>
        pixels.GetPixel((int)((x + Bleed) * PerMm), (int)((y + Bleed) * PerMm));

    private static int Difference(SKColor a, SKColor b) =>
        Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);

    // Red on the left half, blue on the right.
    private void AddArt(string key, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Blue);
        bitmap.Erase(SKColors.Red, SKRectI.Create(0, 0, width / 2, height));
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        _library.Images[key] = png.ToArray();
    }

    [Fact]
    public void Every_style_has_its_own_ID_and_name()
    {
        Assert.Equal(AllStyles.All.Count, AllStyles.All.Select(s => s.Info.Id).Distinct().Count());
        Assert.Equal(AllStyles.All.Count, AllStyles.All.Select(s => (s.Info.IsReal, s.Info.Name)).Distinct().Count());
    }

    [Theory, MemberData(nameof(StyleIds))]
    public async Task Planeswalkers_two_colours_and_blank_cards_work_in_every_style(string style)
    {
        CustomFace[] faces =
        [
            new() { Name = "Walker", ManaCost = "{2}{U}", TypeLine = "Planeswalker — Test", RulesText = "+1: Draw a card.\n−7: Draw seven cards.", Loyalty = "3" },
            new() { Name = "Pair", ManaCost = "{R}{W}", TypeLine = "Instant", RulesText = "Do a thing." },
            new() { Name = "Blank", TypeLine = "Creature — Bear", Power = "2", Toughness = "2" },
        ];
        foreach (var face in faces)
        {
            var card = await Draw(face with { Style = style }, 100);
            Assert.DoesNotContain(card.Warnings, w => w.Part is CardPart.Text or CardPart.Title or CardPart.TypeLine);
        }
    }

    [Theory, MemberData(nameof(StyleIds))]
    public async Task Every_style_covers_the_whole_bleed(string style)
    {
        var (card, pixels) = await DrawPixels(Full with { Style = style });
        using (pixels)
        {
            Assert.Equal((ArtGeometry.Pixels(69.35, 254), ArtGeometry.Pixels(94.35, 254)), (pixels.Width, pixels.Height));
            for (var x = 0; x < pixels.Width; x += 13)
            {
                Assert.True(pixels.GetPixel(x, 0) is { Alpha: 255 } top && top != SKColors.Black);
                Assert.True(pixels.GetPixel(x, pixels.Height - 1) is { Alpha: 255 } bottom && bottom != SKColors.Black);
            }
        }
        Assert.Equal(Enum.GetValues<CardPart>().Except([CardPart.RealName]).Order(), card.Regions.Select(r => r.Part).Order());
    }

    [Theory, MemberData(nameof(StyleIds))]
    public async Task No_text_comes_within_the_safe_margin_of_the_cut(string style)
    {
        // Whatever differs between a blank card and a crammed one is text or the box around it.
        var blank = new CustomFace { Style = style, Colour = CardColour.Red };
        var crammed = blank with
        {
            Name = new string('W', 90), Nickname = string.Join(' ', Enumerable.Repeat("Queen", 20)), ManaCost = "{10}{W/U}{G/P}{X}{X}{B}{B}{B}{R}{R}{R}",
            TypeLine = string.Join(' ', Enumerable.Repeat("Legendary", 14)), RulesText = string.Join('\n', Enumerable.Repeat("+1: Draw {T} a card and then discard another card.", 40)),
            FlavorText = "The end.", Power = "1000", Toughness = "1000000", Artist = new string('g', 150),
        };
        using var a = (await DrawPixels(blank)).Pixels;
        using var b = (await DrawPixels(crammed)).Pixels;

        const double safe = 3.175 - .25; // the outline of a box may cross the margin, and text is well inside its box
        for (var py = 0; py < a.Height; py++)
        {
            for (var px = 0; px < a.Width; px++)
            {
                var (x, y) = ((px + .5) / PerMm - Bleed, (py + .5) / PerMm - Bleed);
                var isSafe = x >= safe && y >= safe && x <= 63 - safe && y <= 88 - safe;
                if (!isSafe && Difference(a.GetPixel(px, py), b.GetPixel(px, py)) > 24)
                    Assert.Fail($"Something is drawn at {x:0.0}, {y:0.0} mm.");
            }
        }
    }

    [Fact]
    public async Task The_finished_picture_keeps_its_cut_position_when_printed()
    {
        var card = await Draw(Full, 600);
        _library.Images["finished"] = card.Png;
        var art = new ArtRef(ArtKind.Custom, "id", "Mine", "finished");
        using (var finished = SKBitmap.Decode(card.Png))
            Assert.Equal(Bleed, ArtGeometry.DetectBleedMm(finished.Width, finished.Height, CardFormat.Standard));

        foreach (var printBleed in new[] { 0, 1.5, Bleed })
        {
            var png = await new CardRenderer(_library).RenderAsync(art, "x", CardFormat.Standard, printBleed, 254, TestContext.Current.CancellationToken);
            using var printed = SKBitmap.Decode(png);

            // The title box starts at 3.2 mm from the cut edge on both sides.
            var row = (int)((6.4 + printBleed) * PerMm);
            var isPanel = Enumerable.Range(0, printed.Width).Where(x => printed.GetPixel(x, row) is { Red: > 200, Green: > 200, Blue: > 200 }).ToArray();
            Assert.InRange(isPanel[0] / PerMm - printBleed, 3.1, 3.6);
            Assert.InRange((isPanel[^1] + 1) / PerMm - printBleed, 63 - 3.6, 63 - 3.1);
        }
    }

    [Fact]
    public async Task The_print_matches_the_preview()
    {
        AddArt("art", 1200, 800);
        var face = Full with { ArtKey = "art", Crop = new(1.4, .4, .5) };
        var (preview, small) = await DrawPixels(face, 150);
        var (print, large) = await DrawPixels(face, 600);
        using var _ = small;
        using var __ = large;

        Assert.Equal(preview.Regions, print.Regions);
        Assert.Equal(preview.Warnings, print.Warnings);
        Assert.Equal(preview.Art, print.Art);
        using var shrunk = large.Resize(small.Info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var difference = 0L;
        for (var y = 0; y < small.Height; y++)
            for (var x = 0; x < small.Width; x++)
                difference += Difference(small.GetPixel(x, y), shrunk.GetPixel(x, y));
        Assert.InRange((double)difference / (small.Width * small.Height), 0, 9); // out of 765 per pixel
    }

    [Fact]
    public async Task Art_goes_where_the_crop_puts_it()
    {
        AddArt("art", 2000, 1000);
        var (card, pixels) = await DrawPixels(Full with { ArtKey = "art" });
        using (pixels)
        {
            var area = card.Art!.Area;
            Assert.True(Difference(At(pixels, area.CentreX - 1, area.CentreY), SKColors.Red) < 20);
            Assert.True(Difference(At(pixels, area.CentreX + 1, area.CentreY), SKColors.Blue) < 20);
        }

        using var moved = (await DrawPixels(Full with { ArtKey = "art", Crop = new(1, 0, .5) })).Pixels;
        Assert.True(Difference(At(moved, card.Art.Area.CentreX + 5, card.Art.Area.CentreY), SKColors.Red) < 20);
    }

    [Fact]
    public async Task The_print_check_notices_soft_and_missing_art()
    {
        AddArt("large", 2400, 3200);
        AddArt("small", 300, 400);
        var borderless = Full with { Style = FrameStyleIds.Borderless };

        Assert.Empty((await Draw(borderless with { ArtKey = "large" })).Warnings);
        Assert.Contains("look soft in print: about 108 dots", Assert.Single((await Draw(borderless with { ArtKey = "small" })).Warnings).Message);
        Assert.Empty((await Draw(borderless with { ArtKey = "large", Crop = new(.9) })).Warnings); // gaps are filled
        Assert.Contains("no art yet", Assert.Single((await Draw(borderless)).Warnings).Message);
        Assert.Contains("missing", Assert.Single((await Draw(borderless with { ArtKey = "gone" })).Warnings).Message);
    }

    [Fact]
    public async Task Gaps_beside_moved_art_are_filled_the_same_on_screen_and_in_print()
    {
        AddArt("art", 1200, 1600);
        var face = Full with { Style = FrameStyleIds.Borderless, ArtKey = "art", Crop = new ArtCrop(.6, .5, .8) };
        var (card, screen) = await DrawPixels(face);
        using var _ = screen;

        using var print = (await DrawPixels(face, 508)).Pixels;
        var area = card.Art!.Area;
        foreach (var (x, y) in new[] { (area.X + 1, area.CentreY), (area.Right - 1, area.CentreY) })
        {
            Assert.True(Difference(At(screen, x, y), x < area.CentreX ? SKColors.Red : SKColors.Blue) < 40);
            Assert.True(Difference(At(screen, x, y), print.GetPixel((int)((x + Bleed) * PerMm * 2), (int)((y + Bleed) * PerMm * 2))) < 20);
        }
    }

    [Theory]
    [InlineData(FrameStyleIds.Standard)]
    [InlineData(FrameStyleIds.Borderless)]
    [InlineData("real-modern")]
    [InlineData("real-borderless")]
    public async Task The_layers_together_look_like_the_whole_card(string style)
    {
        AddArt("art", 1200, 1600);
        var face = Full with { ArtKey = "art", Style = style, Crop = new(1.1, .4, .5) };
        var layers = await _renderer.DrawLayersAsync(face, 150, cancel: TestContext.Current.CancellationToken);
        using var whole = (await DrawPixels(face, 150)).Pixels;
        using var stacked = SKBitmap.Decode(layers.Png);
        using (var canvas = new SKCanvas(stacked))
            foreach (var layer in new[] { layers.Frame, layers.Words })
            {
                using var picture = SKImage.FromEncodedData(layer);
                canvas.DrawImage(picture, 0, 0, SKSamplingOptions.Default);
            }
        for (var y = 0; y < whole.Height; y += 3)
            for (var x = 0; x < whole.Width; x += 3)
                Assert.True(Difference(whole.GetPixel(x, y), stacked.GetPixel(x, y)) < 24, $"{x}, {y}");

        var artOnly = await _renderer.DrawLayersAsync(face, 150, isArtOnly: true, cancel: TestContext.Current.CancellationToken);
        Assert.Equal((null, null), (artOnly.Frame, artOnly.Words));
        Assert.Equal(layers.Png, artOnly.Png);
    }

    [Fact]
    public async Task Each_see_through_box_is_made_solid_on_its_own()
    {
        AddArt("art", 2000, 1000); // red, then blue
        var face = Full with { ArtKey = "art", Style = "borderless", Crop = new(1.4) };
        var layers = await _renderer.DrawLayersAsync(face, 150, cancel: TestContext.Current.CancellationToken);
        Assert.True(layers.SeeThrough.HasFlag(FramePart.Title | FramePart.Text));

        var (card, before) = await DrawPixels(face);
        using var _ = before;
        using var after = (await DrawPixels(face with { Solid = FramePart.Text })).Pixels;
        var (title, text) = (card.AreaOf(CardPart.Title)!.Value, card.AreaOf(CardPart.Text)!.Value);
        // Between the writing and the lower edge, left in red and right in blue.
        double AcrossText(SKBitmap picture) => Difference(At(picture, text.X + 3, text.Bottom - .8), At(picture, text.X + text.Width * .7, text.Bottom - .8));
        Assert.True(AcrossText(before) > 10);
        Assert.True(AcrossText(after) < 4);
        Assert.Equal(At(before, title.CentreX, title.Bottom - .6), At(after, title.CentreX, title.Bottom - .6));
        Assert.Equal(At(before, 31, 30), At(after, 31, 30));
    }

    [Fact]
    public async Task A_frame_without_see_through_boxes_stays_as_it_is()
    {
        AddArt("art", 1200, 1600);
        var face = Full with { ArtKey = "art" };
        Assert.Equal(FramePart.None, (await _renderer.DrawLayersAsync(face, 150, cancel: TestContext.Current.CancellationToken)).SeeThrough);
        Assert.Equal((await Draw(face, 150)).Png, (await Draw(face with { Solid = FramePart.Title | FramePart.Text | FramePart.Stats }, 150)).Png);
    }

    [Fact]
    public async Task Painted_art_comes_in_front_of_the_frame_and_moves_with_the_picture()
    {
        AddArt("art", 2000, 1000); // red, then blue
        var face = Full with { ArtKey = "art", Style = "real-modern", Crop = new(1.4) };
        var (plain, before) = await DrawPixels(face);
        using var _ = before;
        var (placed, bar) = (plain.Art!, plain.AreaOf(CardPart.TypeLine)!.Value);
        var spot = (X: 40.0, bar.Y); // blue, on the upper edge of the type line
        BrushStroke Over(double x, double y, double size, bool isErasing = false) => BrushStroke.Over(placed.Picture, [x - 4, y, x + 4, y], size, isErasing);

        Assert.True(Difference(At(before, spot.X, spot.Y), SKColors.Blue) > 100);
        var painted = face with { InFront = [Over(spot.X, spot.Y, 3)] };
        using var after = (await DrawPixels(painted)).Pixels;
        Assert.True(Difference(At(after, spot.X, spot.Y), SKColors.Blue) < 20);
        Assert.Equal(At(before, 20, spot.Y), At(after, 20, spot.Y));

        using var erased = (await DrawPixels(face with { InFront = [.. painted.InFront!, Over(spot.X, spot.Y, 5, isErasing: true)] })).Pixels;
        Assert.Equal(At(before, spot.X, spot.Y), At(erased, spot.X, spot.Y));

        using var moved = (await DrawPixels(painted with { Crop = face.Crop.Drag(0, 10, placed) })).Pixels;
        Assert.Equal(At(before, spot.X, bar.Y), At(moved, spot.X, bar.Y));
        Assert.True(Difference(At(moved, spot.X, spot.Y + 10), SKColors.Blue) < 20);

        // Nothing is painted where the picture has been cut away.
        using var cut = (await DrawPixels(painted with { Crop = face.Crop.CutTo(ArtSide.Bottom, .5) })).Pixels;
        Assert.Equal(At(before, spot.X, bar.Y), At(cut, spot.X, bar.Y));
    }

    [Fact]
    public async Task Painted_art_has_a_layer_of_its_own_below_the_text()
    {
        AddArt("art", 1200, 1600);
        var face = Full with { ArtKey = "art", Style = "real-modern", Crop = new(1.4) };
        Assert.Null((await _renderer.DrawLayersAsync(face, 150, cancel: TestContext.Current.CancellationToken)).InFront);

        var art = (await Draw(face, 150)).Art!.Picture;
        face = face with { InFront = [BrushStroke.Over(art, [0, 7, 63, 7], 8, isErasing: false)] };
        var layers = await _renderer.DrawLayersAsync(face, 150, cancel: TestContext.Current.CancellationToken);
        var artOnly = await _renderer.DrawLayersAsync(face, 150, isArtOnly: true, cancel: TestContext.Current.CancellationToken);
        Assert.Equal(layers.InFront, artOnly.InFront);

        using var whole = (await DrawPixels(face, 150)).Pixels;
        using var stacked = SKBitmap.Decode(layers.Png);
        using (var canvas = new SKCanvas(stacked))
            foreach (var layer in new[] { layers.Frame, layers.InFront, layers.Words })
            {
                using var picture = SKImage.FromEncodedData(layer);
                canvas.DrawImage(picture, 0, 0, SKSamplingOptions.Default);
            }
        for (var y = 0; y < whole.Height; y += 3)
            for (var x = 0; x < whole.Width; x += 3)
                Assert.True(Difference(whole.GetPixel(x, y), stacked.GetPixel(x, y)) < 24, $"{x}, {y}");
    }

    [Fact]
    public async Task What_is_cut_off_the_art_is_not_drawn()
    {
        AddArt("art", 2000, 1000); // red, then blue
        var (card, pixels) = await DrawPixels(Full with { ArtKey = "art", Crop = ArtCrop.Automatic.CutTo(ArtSide.Left, .5) });
        using var _ = pixels;
        for (var x = card.Art!.Area.X + 1; x < card.Art.Area.Right; x += 3)
            Assert.True(Difference(At(pixels, x, card.Art.Area.CentreY), SKColors.Blue) < 40);
        Assert.Equal(card.Art.Picture.CentreX, card.Art.Kept.X, 3);
    }

    [Fact]
    public async Task Every_symbol_in_the_glossary_can_be_drawn()
    {
        var codes = SymbolGlossary.Groups.SelectMany(g => g.Symbols).Select(s => s.Code).ToArray();
        var drawn = await _renderer.DrawTextSymbolsAsync(codes, TestContext.Current.CancellationToken);
        Assert.Equal(codes, drawn.Keys);
        Assert.All(drawn.Values, png =>
        {
            using var picture = SKBitmap.Decode(png);
            Assert.True(picture.GetPixel(picture.Width / 2, 6).Alpha > 0);
        });
    }

    [Fact]
    public async Task The_whole_art_can_be_had_small()
    {
        AddArt("art", 2000, 1000);
        using var small = SKBitmap.Decode(await _renderer.DrawArtAsync("art", TestContext.Current.CancellationToken));
        Assert.Equal(2, (double)small.Width / small.Height, .02);
        Assert.InRange(small.Width, 100, 1500);
        Assert.Null(await _renderer.DrawArtAsync("gone", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Text_shrinks_to_fit_and_says_when_it_is_too_small_or_too_long()
    {
        AddArt("art", 2400, 3200);
        var card = Full with { ArtKey = "art", FlavorText = "" };
        CustomFace With(int sentences) => card with { RulesText = string.Join(' ', Enumerable.Repeat("Whenever another creature enters, you gain 1 life and draw a card.", sentences)) };

        Assert.Empty((await Draw(With(4))).Warnings);
        Assert.Contains("too small to read", Assert.Single((await Draw(With(10))).Warnings).Message);

        var (tooLong, pixels) = await DrawPixels(With(60));
        using var _ = pixels;
        using var normal = (await DrawPixels(With(1))).Pixels;
        Assert.Contains("too much text", Assert.Single(tooLong.Warnings).Message);

        // It never runs over the small print below the box.
        for (var x = 3.5; x < 60; x += .2)
            Assert.Equal(At(normal, x, 82), At(pixels, x, 82));
    }

    [Fact]
    public async Task Long_names_shrink_beside_the_mana_cost_and_are_cut_off_only_as_a_last_resort()
    {
        AddArt("art", 2400, 3200);
        var card = Full with { ArtKey = "art" };

        Assert.Empty((await Draw(card with { Name = "Stomping Ground of the Elder" })).Warnings);
        Assert.Contains("very small", Assert.Single((await Draw(card with { Name = "Asmoranomardicadaistinaculdacar the Long" })).Warnings).Message);
        var endless = await Draw(card with { Name = string.Join(' ', Enumerable.Repeat("Endless", 20)) });
        Assert.Contains("cut off", Assert.Single(endless.Warnings).Message);

        var (title, cost) = (endless.AreaOf(CardPart.Title)!.Value, endless.AreaOf(CardPart.ManaCost)!.Value);
        Assert.True(title.Right <= cost.X + 1e-9);
    }

    [Fact]
    public async Task A_nickname_puts_the_real_name_in_a_smaller_box_below_the_title()
    {
        var plain = await Draw(Full);
        Assert.Null(plain.AreaOf(CardPart.RealName));

        var (named, pixels) = await DrawPixels(Full with { Nickname = "Home" });
        using var _ = pixels;
        var (title, real) = (named.AreaOf(CardPart.Title)!.Value, named.AreaOf(CardPart.RealName)!.Value);

        Assert.True(real.Y >= title.Bottom - .01 && real.Height < title.Height && real.Width < title.Width + 10);
        Assert.True(Difference(At(pixels, real.X + .5, real.CentreY), FramePalette.For(CardColour.Green).Deep) < 12);

        // Switched on but empty: somewhere to type it, and nothing extra drawn.
        Assert.NotNull((await Draw(Full with { Nickname = "" })).AreaOf(CardPart.RealName));
        Assert.Equal((await Draw(Full)).Png, (await Draw(Full with { Nickname = "" })).Png);
    }

    [Fact]
    public async Task Unknown_symbols_and_styles_still_draw()
    {
        var card = await Draw(Full with { Style = "from-another-version", RulesText = "Roll {CHAOS}, 日本語 and \U0001F600 \uD83D." });

        Assert.Contains(card.Warnings, w => w.Message.Contains("{CHAOS} isn't a symbol"));
        Assert.Equal((await Draw(Full)).AreaOf(CardPart.Text), card.AreaOf(CardPart.Text)); // drawn as standard
    }

    [Fact]
    public async Task Two_colour_cards_show_both_colours()
    {
        using var pixels = (await DrawPixels(Full with { Colour = null, ManaCost = "{U}{R}" })).Pixels;
        var (left, right) = (At(pixels, 1, 44), At(pixels, 62, 44));
        Assert.True(left.Blue > left.Red && right.Red > right.Blue);
    }

    [Fact]
    public void Our_own_frames_are_offered_first_and_then_the_real_ones()
    {
        Assert.Equal(
            [typeof(StandardFrame), typeof(BorderlessFrame), typeof(LandFrame), typeof(PlaneswalkerFrame), typeof(SagaFrame), typeof(TokenFrame)],
            AllStyles.All.Take(6).Select(s => s.GetType()));
        Assert.Equal(AlternateFrames.All, AllStyles.All.Skip(6).Take(AlternateFrames.All.Count));
        Assert.Equal(RealFrames.Plans.Select(p => p.Id), AllStyles.All.Skip(6 + AlternateFrames.All.Count).Select(s => s.Info.Id));
        Assert.Equal(AllStyles.All.Select(s => s.Info), _renderer.Styles);
    }
}

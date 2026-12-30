using System.Text;
using Playtest.Core.Creator;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Creator.Real;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

public sealed class RealFrameTests
{
    private readonly FakeFramePack _pack = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private CustomCardRenderer Renderer(FakeFramePack? pack = null) => new(new FakeLibrary(), pack ?? _pack);

    private static CustomFace Face(string cost, string type = "Creature — Elf", string text = "{T}: Draw a card.") =>
        new() { Name = "Mossy Hollow", ManaCost = cost, TypeLine = type, RulesText = text, Style = "real-modern" };

    public static TheoryData<string> Styles => [.. RealFrames.Plans.Select(p => p.Id)];

    [Theory, MemberData(nameof(Styles))]
    public async Task Every_frame_draws_every_kind_of_card_without_running_off_it(string style)
    {
        CustomFace[] faces =
        [
            Face("{2}{G/U}{W/P}") with { FlavorText = "\"Words.\"\n—Someone", Power = "2", Toughness = "3", Artist = "A" }, Face("{U}{R}"), Face("{W}{U}{B}"),
            Face("{3}", "Legendary Artifact — Vehicle"), Face("{10}", "Creature — Eldrazi"), Face("", "Land — Island Mountain"), Face("", "Land", "{T}: Add {G}."),
            Face("{U}", "Legendary Planeswalker — Mage", "+1: Draw.\n0: Untap.\n−7: Win.") with { Loyalty = "3" }, Face("{R}", "Enchantment — Saga", "(As this Saga enters.)\nI, II — Draw.\nIII — Win."),
        ];
        foreach (var face in faces)
        {
            var drawn = await Renderer().DrawAsync(face with { Style = style }, 60, Cancel);
            Assert.NotEmpty(drawn.Png);
            Assert.All(drawn.Regions.Where(r => r.Part != CardPart.Art), r => Assert.True(r.Area is { X: >= 2, Y: >= 2, Right: <= 61, Bottom: <= 87 }, $"{r}"));
            Assert.DoesNotContain(drawn.Warnings, w => w.Part != CardPart.Art);
        }
    }

    [Theory]
    [InlineData("real-modern", "{G}", "Creature", "m15/nickname/m15NicknameTitleG.png")]
    [InlineData("real-modern", "{U}{R}", "Creature", "m15/nickname/m15NicknameTitleU.png,m15/nickname/m15NicknameTitleR.png")]
    [InlineData("real-modern", "{G}", "Legendary Creature", "m15/nickname/m15NicknameTitleG.png,m15/nickname/m15NicknameCrownG.png")]
    [InlineData("real-universes", "{G}", "Legendary Creature", "m15/nickname/m15NicknameTitleG.png")]
    [InlineData("real-planeswalker", "{U}", "Legendary Planeswalker", "planeswalker/nickname/planeswalkerNicknameFrameU.png")]
    [InlineData("real-1993", "{G}", "Creature", "")]
    public async Task A_nickname_uses_the_real_strip_for_the_cards_own_name(string style, string cost, string type, string files)
    {
        var face = Face(cost, type) with { Style = style };
        await Renderer().DrawAsync(face, 60, Cancel);
        Assert.DoesNotContain(_pack.Fetched, f => f.Contains("ickname", StringComparison.Ordinal));

        await Renderer().DrawAsync(face with { Nickname = "Home" }, 60, Cancel);
        Assert.Equal(files.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(f => "img/frames/" + f).Order(),
            _pack.Fetched.Where(f => f.Contains("ickname", StringComparison.Ordinal)).Order());
    }

    [Fact]
    public async Task The_bar_with_the_name_can_be_solid_while_the_strip_below_stays_see_through()
    {
        var renderer = new CustomCardRenderer(new FakeLibrary(), new SeeThroughPictures(_pack));
        var face = Face("{G}") with { Name = "", Nickname = "Home", Style = "real-borderless" };
        var seen = await renderer.DrawLayersAsync(face, 60, cancel: Cancel);
        Assert.True(seen.SeeThrough.HasFlag(FramePart.Title | FramePart.RealName | FramePart.TypeLine | FramePart.Text));

        var solid = await renderer.DrawLayersAsync(face with { Solid = FramePart.Title }, 60, cancel: Cancel);
        Assert.Equal(seen.SeeThrough, solid.SeeThrough);
        Assert.Equal(255, Alpha(solid, CardPart.Title));
        foreach (var part in new[] { CardPart.RealName, CardPart.TypeLine, CardPart.Text })
        {
            Assert.InRange(Alpha(solid, part), 100, 220);
            Assert.Equal(Alpha(seen, part), Alpha(solid, part));
        }

        static int Alpha(DrawnCard card, CardPart part)
        {
            using var frame = SKBitmap.Decode(card.Frame);
            var area = card.AreaOf(part)!.Value;
            return frame.GetPixel((int)((area.CentreX + 3.175) / 69.35 * frame.Width), (int)((area.CentreY + 3.175) / 94.35 * frame.Height)).Alpha;
        }
    }

    private sealed class SeeThroughPictures(FakeFramePack pack) : IFramePack
    {
        public IReadOnlySet<string> Names => pack.Names;
        public Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default) => pack.FetchAsync(names, cancel);
        public string? IconFor(string set) => pack.IconFor(set);

        public byte[] Read(string name)
        {
            if (!name.EndsWith(".png", StringComparison.Ordinal)) return pack.Read(name);
            using var picture = new SKBitmap(63, 88);
            picture.Erase(SKColors.Green.WithAlpha(128));
            using var png = picture.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }
    }

    [Fact]
    public async Task Saga_chapters_start_below_the_strip()
    {
        var saga = Face("{R}", "Enchantment — Saga", "I, II — Draw.\nIII — Win.") with { Style = "real-saga", Nickname = "Home" };
        var drawn = await Renderer().DrawAsync(saga, 60, Cancel);
        Assert.True(drawn.AreaOf(CardPart.Text)!.Value.Y >= drawn.AreaOf(CardPart.RealName)!.Value.Bottom);
    }

    [Theory]
    [InlineData("{1}{U}{R}", "Creature", "", "ur", false)]
    [InlineData("{R}{W}", "Creature", "", "rw", false)]
    [InlineData("{W}{U}{B}", "Creature", "", "m", false)]
    [InlineData("", "Land — Island Swamp", "({T}: Add {U} or {B}.)", "ub", true)]
    [InlineData("", "Land", "{T}: Add one mana of any color.", "m", true)]
    [InlineData("", "Land", "{2}{R}, {T}: Draw a card. {T}: Add {C}.", "", true)]
    public void Colours_are_worked_out_as_on_real_cards(string cost, string type, string text, string colours, bool isLand)
    {
        var look = RealLook.For(Face(cost, type, text));
        Assert.Equal((colours, isLand), (look.Colours, look.IsLand));
    }

    [Fact]
    public async Task Two_colours_share_the_frame_left_and_right()
    {
        using var card = SKBitmap.Decode((await Renderer().DrawAsync(Face("{U}{R}"), 60, Cancel)).Png);
        Assert.Equal((new SKColor(0, 0, 255), new SKColor(255, 0, 0)), (card.GetPixel(2, card.Height - 3), card.GetPixel(card.Width - 3, card.Height - 3)));
    }

    [Fact]
    public async Task A_split_frame_can_keep_gold_behind_the_name()
    {
        using var card = SKBitmap.Decode((await Renderer().DrawAsync(Face("{U}{R}") with { Name = "", Style = "real-ravnica" }, 60, Cancel)).Png);
        SKColor At(double x, double y) => card.GetPixel((int)((x + 3.175) / 69.35 * card.Width), (int)((y + 3.175) / 94.35 * card.Height));
        Assert.Equal((new SKColor(0, 0, 255), new SKColor(255, 0, 0), new SKColor(255, 215, 0)), (At(1, 40), At(62, 40), At(30, 7)));
    }

    [Theory]
    [InlineData("real-core21", "{R}", "Creature", true)]
    [InlineData("real-core21", "{R}{G}{W}", "Creature", false)]
    [InlineData("real-core21", "{3}", "Artifact", false)]
    [InlineData("real-glass", "", "Land", false)]
    [InlineData("real-modern", "", "Land — Island Swamp", true)]
    [InlineData("real-skyscraper", "", "Land", true)]
    [InlineData("real-skyscraper", "{R}", "Creature", false)]
    public void A_frame_suits_only_the_cards_it_was_printed_for(string style, string cost, string type, bool suits)
    {
        string[] have = ["m15/m21/m15M21FrameR", "dmu/stainedGlass/r", "m15/new/l", "snc/skyscraper/c", "snc/skyscraper/r"];
        var renderer = Renderer(new FakeFramePack(have.Select(h => $"img/frames/{h}.png").ToHashSet()));
        Assert.Equal(suits, renderer.Suits(Face(cost, type, ""), style));
    }

    [Fact]
    public void Showcase_frames_have_their_own_names_and_are_told_apart()
    {
        Assert.Equal(RealFrames.Plans.Count, RealFrames.Plans.Select(p => p.Id).Distinct().Count());
        Assert.Equal(RealFrames.Plans.Count, RealFrames.Plans.Select(p => p.Name).Distinct().Count());
        Assert.InRange(RealFrames.Plans.Count(p => p.IsShowcase), 30, 60);
    }

    [Theory]
    [InlineData("khm-m", "khm-m.svg")]
    [InlineData("khm-s", "khm-r.svg")] // no such colour, so the nearest there is
    [InlineData("cmm-u", "cmm-u.png")]
    [InlineData("zzz-r", null)]
    [InlineData("", null)]
    [InlineData("../x-r", null)]
    public void A_set_symbol_is_found_by_set_and_rarity(string symbol, string? file)
    {
        var pack = new FakeFramePack(new[] { "khm-r.svg", "khm-m.svg", "cmm-u.png", "mic-m.svg" }.Select(n => "img/setSymbols/official/" + n).ToHashSet());
        Assert.Equal(file is null ? null : "img/setSymbols/official/" + file, new FrameParts(pack).Sets.FileFor(symbol));
    }

    [Theory]
    [InlineData("new-c", 0, 0, 0, 255)]
    [InlineData("new-u", 0xD9, 0xEA, 0xF3, 0)]
    [InlineData("new-r", 0xE3, 0xCD, 0x99, 0)]
    [InlineData("new-m", 0xF3, 0x99, 0x21, 0)]
    public async Task A_plain_black_symbol_gets_its_raritys_colours(string symbol, int red, int green, int blue, int edge)
    {
        var pack = new FakeFramePack(new HashSet<string>(), """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100"><rect width="100" height="100"/></svg>""");
        var parts = new FrameParts(pack);
        await parts.PrepareAsync([parts.Sets.FileFor(symbol)!], Cancel);
        using var drawn = new SKBitmap(216, 216);
        using (var canvas = new SKCanvas(drawn))
        {
            canvas.Scale(216 / 3.7f);
            parts.Sets.Open(symbol)!.Draw(canvas, new(0, 0, 3.7, 3.7), isCentred: true);
        }
        var middle = drawn.GetPixel(108, 108);
        Assert.InRange(Math.Abs(middle.Red - red) + Math.Abs(middle.Green - green) + Math.Abs(middle.Blue - blue), 0, 12);
        Assert.InRange((int)drawn.GetPixel(108, 4).Red, edge - 3, edge + 3);
    }

    [Theory]
    [InlineData("")] // there is no such icon
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>x</script></svg>")]
    public async Task A_card_is_drawn_without_a_symbol_that_cannot_be_used(string icon)
    {
        var pack = new FakeFramePack(null, icon);
        var parts = new FrameParts(pack);
        await parts.PrepareAsync(["icons/new.svg"], Cancel);
        var sets = new SetSymbols(new OnlyIcons(pack), parts);
        Assert.Null(sets.Open("new-r"));
    }

    [Fact]
    public async Task A_symbol_that_was_not_fetched_yet_is_no_error_and_appears_once_it_is()
    {
        var pack = new FakeFramePack(null, """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100"><rect width="100" height="100"/></svg>""");
        var parts = new FrameParts(pack);
        var sets = new SetSymbols(new OnlyIcons(pack), parts);
        Assert.Null(sets.Open("new-r"));
        await parts.PrepareAsync(["icons/new.svg"], Cancel);
        Assert.NotNull(sets.Open("new-r"));
    }

    [Fact]
    public async Task A_symbol_can_be_drawn_by_itself_for_choosing()
    {
        var renderer = Renderer();
        using var picture = SKBitmap.Decode(await renderer.DrawSymbolAsync("khm-m", Cancel));
        Assert.Equal(48, picture.Height);
        Assert.Equal(new SKColor(255, 0, 255), picture.GetPixel(picture.Width / 2, 24));
        Assert.Null(await renderer.DrawSymbolAsync("not a symbol", Cancel));
    }

    private sealed class OnlyIcons(FakeFramePack pack) : IFramePack
    {
        public IReadOnlySet<string> Names { get; } = new HashSet<string>();
        public Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default) => pack.FetchAsync(names, cancel);
        public string? IconFor(string set) => pack.IconFor(set);
        public byte[] Read(string name) => pack.Read(name);
    }

    [Fact]
    public async Task Only_the_files_a_card_needs_are_fetched()
    {
        await Renderer().DrawAsync(Face("{R}", "Legendary Creature — Elf"), 60, Cancel);
        Assert.Contains("img/frames/m15/new/r.png", _pack.Fetched);
        Assert.Contains("img/frames/m15/crowns/new/r.png", _pack.Fetched);
        Assert.Contains("img/manaSymbols/t.svg", _pack.Fetched);
        Assert.DoesNotContain("img/frames/m15/new/u.png", _pack.Fetched);
        Assert.InRange(_pack.Fetched.Count, 5, 15);
    }

    [Fact]
    public async Task Text_stays_clear_of_the_corner_box()
    {
        var face = Face("{W}", text: string.Join('\n', Enumerable.Repeat("Whenever this creature attacks, draw a card and then discard a card.", 4))) with { FlavorText = "*Words* that go right across to the far side of the card." };
        await Renderer().DrawAsync(face, 60, Cancel); // loads the fonts
        var style = RealFrames.All(new FrameParts(_pack))[0];
        var layout = style.Layout(face, FramePalette.For(face));
        var l = layout.Letters;
        var rows = TextRows.For(face, BadgeKind.None);
        for (var words = 1; words < 12; words++)
        {
            var longer = face with { FlavorText = string.Join(' ', Enumerable.Repeat("going across", words)), Power = "2", Toughness = "2" };
            var mine = layout;
            Assert.False(FaceText.Prepare(longer, ref mine).Block.Touches(layout.Stats), $"{words}");
        }
        Assert.True(TextBlock.Fit(rows, layout.Text, l.TitleSize, 3, letters: l).Touches(layout.Text));
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>x</script></svg>")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><image href='https://example.com/a.png'/></svg>")]
    [InlineData("<!DOCTYPE svg [<!ENTITY a 'b'>]><svg xmlns='http://www.w3.org/2000/svg'><path d='&a;'/></svg>")]
    [InlineData("<html/>")]
    [InlineData("MZ")]
    public void A_symbol_with_anything_but_shapes_is_refused(string svg) =>
        Assert.Throws<InvalidDataException>(() => SimpleSvg.Read(Encoding.UTF8.GetBytes(svg)));

    [Fact]
    public void Symbol_shapes_can_be_grouped_moved_and_coloured()
    {
        using var picture = SimpleSvg.Read(Encoding.UTF8.GetBytes("""
            <!DOCTYPE svg PUBLIC "x" "http://example.com/x.dtd">
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="10 10 100 100"><g transform="translate(10,10) scale(2)" style="fill:#00ff00"><polygon points="0,0 25,0 25,50 0,50"/></g></svg>
            """));
        using var bitmap = new SKBitmap(100, 100);
        using (var canvas = new SKCanvas(bitmap))
            canvas.DrawPicture(picture);
        Assert.Equal((new SKColor(0, 255, 0), SKColors.Empty), (bitmap.GetPixel(25, 50), bitmap.GetPixel(75, 50)));
    }

    [Theory]
    [InlineData("\"Hi,\" it's Bob's \"dog.\"", "“Hi,” it’s Bob’s “dog.”")]
    [InlineData("—\"Love\"", "—“Love”")]
    [InlineData("(\"a\")", "(“a”)")]
    public void Quote_marks_are_curly_on_real_frames(string typed, string printed) => Assert.Equal(printed, TextRows.Curl(typed));
}

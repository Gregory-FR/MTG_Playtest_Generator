using System.Net;
using System.Text.Json.Nodes;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Creator.Frames;
using Playtest.Rendering.Creator.Real;
using Playtest.Rendering.Tests.Creator;
using Playtest.Services.Images;
using Playtest.Services.Drives;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Web;
using Playtest.Services.Web;
using SkiaSharp;

namespace Playtest.Services.Tests.Scryfall;

public sealed class FrameArtTests : IDisposable
{
    private const string Printing = "8ae6fc26-cfad-4da8-98d9-49c27c24d293";
    private const string Crop = "https://cards.scryfall.io/art_crop/front/8/a/" + Printing + ".jpg?1";

    private readonly TempFolder _folder = new();
    private readonly FileImageLibrary _library;
    private readonly FakeWeb _images = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Picture()) });
    private readonly CustomCardRenderer _renderer;

    public FrameArtTests()
    {
        _library = new FileImageLibrary(_folder.Path, new WorkerImageSanitizer());
        var parts = new FrameParts(new FakeFramePack());
        _renderer = new CustomCardRenderer(_library, new FrameStyles([new StandardFrame(), .. RealFrames.All(parts)]), parts);
    }

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static byte[] Picture()
    {
        using var bitmap = new SKBitmap(626, 457);
        bitmap.Erase(SKColors.Orange);
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private FrameArt Finder(FakeWeb api, string typeLine = "Creature") =>
        new(FakeScryfall.Api(api), new ScryfallPictures(new AllowedHttp([ScryfallArt.ImageHost], _images), _library, new FetchedImages(Path.Combine(_folder.Path, "fetched.txt"))), new Cards(typeLine), _renderer, _library,
            new ScryfallSets(FakeScryfall.Api(new FakeWeb(_ => FakeScryfall.Json(new { data = Array.Empty<object>() }))), new HashSet<string>(), Path.Combine(_folder.Path, "sets.json")));

    private static FakeWeb Api(string crop = Crop) => new(_ =>
    {
        var card = FakeScryfall.Card("Mossy Hollow");
        (card["artist"], card["image_uris"]) = ("A | Painter", new JsonObject { ["art_crop"] = crop });
        return FakeScryfall.Json(card);
    });

    [Fact]
    public async Task Every_frame_is_offered_except_those_for_other_kinds_of_card()
    {
        var options = await Finder(Api(), "Land").FindAsync("Mossy Hollow", Cancel);

        Assert.Equal(["Modern", "Extended art", "Borderless", "Full art", "Universes Beyond", "Starfield (Nyx)", "Snow", "Neon Dynasty", "2003", "1997", "1993"],
            options.Take(11).Select(o => o.Style.Replace(" frame", "")));
        Assert.Equal(_renderer.Styles.Where(s => s is { IsReal: true, OnlyFor: null }).Select(s => $"{s.Name} frame"), options.Select(o => o.Style));
        Assert.Single(_images.Requests); // one picture, however many frames
        foreach (var (type, frame, count) in new[] { ("Enchantment — Saga", "Saga frame", 4), ("Legendary Planeswalker — Jace", "Planeswalker frame", 4), ("Token Creature — Elf", "Token frame", 3) }) // the full-art token has no room for text
        {
            var suited = await Finder(Api(), type).FindAsync("Mossy Hollow", Cancel);
            Assert.Equal((frame, count), (suited[0].Style, suited.Count));
        }
        Assert.All(options, o => Assert.True(o is { NeedsFrame: false, Dpi: > 50, Art.Kind: ArtKind.Frame }));
    }

    [Fact]
    public async Task A_frame_never_printed_for_such_a_card_is_left_out()
    {
        var creature = (await Finder(Api()).FindAsync("Mossy Hollow", Cancel)).Select(o => o.Style).ToArray();
        Assert.DoesNotContain("New Capenna skyscraper frame", creature); // only ever on lands
        Assert.Contains("Kaldheim frame", creature);
    }

    [Fact]
    public async Task Frames_chosen_before_Scryfall_changed_its_pictures_use_the_new_ones()
    {
        var finder = Finder(Api());
        await finder.FetchPreviewAsync(new ArtRef(ArtKind.Frame, $"real-modern|{Crop}|Painter|Mossy Hollow", "Modern"), Cancel);
        Assert.Equal(Crop.Replace("art_crop", "art").Replace(".jpg", ".webp"), Assert.Single(_images.Requests).AbsoluteUri);
    }

    [Fact]
    public async Task The_art_the_card_has_now_is_used_and_kept_from_frame_to_frame()
    {
        var api = Api();
        var finder = Finder(api);
        var printing = new ArtRef(ArtKind.Scryfall, $"https://cards.scryfall.io/grid/front/8/a/{Printing}.webp?1 https://cards.scryfall.io/png/front/8/a/{Printing}.png?1", "A set");
        var first = await finder.FindAsync("Mossy Hollow", printing, Cancel);
        Assert.Equal($"/cards/{Printing}", Assert.Single(api.Requests).AbsolutePath);

        var again = await finder.FindAsync("Mossy Hollow", first[3].Art, Cancel);
        Assert.Equal(first.Select(o => o.Art.Key), again.Select(o => o.Art.Key));
        Assert.Single(api.Requests);

        await finder.FindAsync("Mossy Hollow", null, Cancel);
        Assert.Equal("?exact=Mossy%20Hollow", api.Requests[^1].Query);
    }

    // These keys are in saved projects, so they may never change.
    [Fact]
    public async Task A_frames_key_is_written_as_it_always_was()
    {
        const string art = $"https://cards.scryfall.io/art/front/8/a/{Printing}.webp?1";
        var finder = Finder(new FakeWeb(_ =>
        {
            var card = FakeScryfall.Card("Mossy Hollow");
            (card["artist"], card["set"], card["rarity"], card["image_uris"]) = ("A | Painter", "khm", "mythic", new JsonObject { ["art_crop"] = Crop });
            return FakeScryfall.Json(card);
        }));
        var fromScryfall = (await finder.FindAsync("Mossy Hollow", Cancel))[0].Art;
        Assert.Equal($"real-modern|{art}|A   Painter|Mossy Hollow|khm-m", fromScryfall.Key);
        Assert.Equal($"real-borderless|{art}|A   Painter|Mossy Hollow|khm-m", (await finder.FullArtAsync("Mossy Hollow", fromScryfall, Cancel)).Key);

        var picture = await _library.AddAsync(new MemoryStream(Picture()), Cancel);
        Assert.Equal($"real-borderless|own:{picture}||Mossy Hollow|", (await finder.WithPictureAsync("Mossy Hollow", null, picture, Cancel)).Key);
        Assert.Equal($"real-modern|own:{picture}||Mossy Hollow|khm-m", (await finder.WithPictureAsync("Mossy Hollow", fromScryfall, picture, Cancel)).Key);

        // One from before there were symbols, and one with a symbol that can't be.
        foreach (var saved in new[] { $"real-1997|{Crop}|Painter|Mossy Hollow", $"real-1997|{art}|Painter|Mossy Hollow|../x" })
            Assert.Equal($"real-modern|{art}|Painter|Mossy Hollow|", (await finder.FindAsync("Mossy Hollow", new ArtRef(ArtKind.Frame, saved, "1997 frame"), Cancel))[0].Art.Key);
    }

    [Fact]
    public async Task A_frame_is_drawn_small_for_the_screen_and_sharp_for_print()
    {
        var finder = Finder(Api());
        var art = (await finder.FindAsync("Mossy Hollow", Cancel)).Single(o => o.Style == "1997 frame").Art;

        art = await finder.FetchPreviewAsync(art, Cancel);
        Assert.False(art.IsReadyToPrint);
        art = await finder.PullFullSizeAsync(art, Cancel);
        Assert.True(art.IsReadyToPrint);
        Assert.Equal((601, 817), Size(art.PreviewKey!));
        Assert.Equal((2184, 2972), Size(art.LibraryKey!));
    }

    [Fact]
    public async Task A_card_is_made_full_art_with_the_art_it_has()
    {
        var finder = Finder(Api());
        var modern = (await finder.FindAsync("Mossy Hollow", Cancel))[0].Art;
        var full = await finder.FullArtAsync("Mossy Hollow", modern, Cancel);
        Assert.Equal((ArtKind.Frame, "Borderless frame"), (full.Kind, full.Label));
        Assert.Equal(modern.Key.Replace("real-modern", "real-borderless"), full.Key);
        Assert.Equal("Borderless planeswalker frame", (await Finder(Api(), "Legendary Planeswalker — Jace").FullArtAsync("Mossy Hollow", null, Cancel)).Label);
        await Assert.ThrowsAsync<OutsideServiceException>(() => Finder(Api(), "Enchantment — Saga").FullArtAsync("Mossy Hollow", null, Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FullArtAsync("Unknown", null, Cancel));
    }

    [Fact]
    public async Task My_own_picture_goes_in_the_frame_and_stays_from_frame_to_frame()
    {
        var finder = Finder(Api());
        var picture = await _library.AddAsync(new MemoryStream(Picture()), Cancel);
        var art = await finder.WithPictureAsync("Mossy Hollow", null, picture, Cancel);
        Assert.Equal("Borderless frame", art.Label);
        Assert.NotNull((await finder.PullFullSizeAsync(art, Cancel)).LibraryKey);

        var retro = (await finder.FindAsync("Mossy Hollow", art, Cancel)).Single(o => o.Style == "1997 frame");
        Assert.Equal("Your own picture", retro.Source);
        Assert.Equal("1997 frame", (await finder.WithPictureAsync("Mossy Hollow", retro.Art, picture, Cancel)).Label);
        var face = await finder.FaceAsync("Mossy Hollow", retro.Art, Cancel);
        Assert.Equal(("real-1997", picture), (face.Style, face.ArtKey));
        Assert.True(face.Crop.IsAutomatic);
        Assert.Empty(_images.Requests); // nothing was needed from Scryfall

        var elsewhere = art with { Key = art.Key.Replace(picture, new string('a', 64)) };
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(elsewhere, Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(art with { Key = art.Key.Replace(picture, "../../secret") }, Cancel));
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("retro|https://example.com/art.png|Someone|Mossy Hollow")]
    [InlineData("retro|http://cards.scryfall.io/art.png|Someone|Mossy Hollow")]
    public async Task A_project_file_cannot_send_the_app_somewhere_else(string key)
    {
        await Assert.ThrowsAsync<OutsideServiceException>(() => Finder(Api()).FetchPreviewAsync(new ArtRef(ArtKind.Frame, key, "x"), Cancel));
        Assert.Empty(_images.Requests);
    }

    [Fact]
    public async Task No_frames_are_offered_without_text_or_art()
    {
        Assert.Empty(await Finder(Api()).FindAsync("Unknown", Cancel));
        Assert.Empty(await Finder(Api("https://example.com/art.jpg")).FindAsync("Mossy Hollow", Cancel));
        Assert.Empty(await Finder(new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).FindAsync("Mossy Hollow", Cancel));
    }

    private (int, int) Size(string key)
    {
        using var stream = _library.OpenRead(key);
        using var image = SKBitmap.Decode(stream);
        return (image.Width, image.Height);
    }

    private sealed class Cards(string typeLine) : ICardDatabase
    {
        public Task<CardLookup> FindAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default) => Task.FromResult(new CardLookup(
            names.Where(n => n == "Mossy Hollow").ToDictionary(n => n, n => new CardInfo(n, [new CardFace(n, "{G}", typeLine, "Made up.")])), []));
    }
}

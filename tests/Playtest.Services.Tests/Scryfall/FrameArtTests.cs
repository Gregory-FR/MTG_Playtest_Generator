using System.Net;
using System.Text.Json.Nodes;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Projects;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Tests.Creator;
using Playtest.Services.Images;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Http;
using Playtest.Services.Http;
using SkiaSharp;

namespace Playtest.Services.Tests.Scryfall;

public sealed class FrameArtTests : IDisposable
{
    private const string Printing = "8ae6fc26-cfad-4da8-98d9-49c27c24d293";
    private const string Art = "https://cards.scryfall.io/art/front/8/a/" + Printing + ".webp?1";
    private const string Crop = "https://cards.scryfall.io/art_crop/front/8/a/" + Printing + ".jpg?1";

    private readonly TempFolder _folder = new();
    private readonly FileImageLibrary _library;
    private readonly FakeWeb _images = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Picture()) });
    private readonly CustomCardRenderer _renderer;

    public FrameArtTests()
    {
        _library = new FileImageLibrary(_folder.Path, new WorkerImageSanitizer());
        _renderer = new CustomCardRenderer(_library, new FakeFramePack());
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
        new(FakeScryfall.Api(api), new ScryfallPictures(new AllowedHttp([ScryfallArt.ImageHost], _images), _library, new FetchedImages(Path.Combine(_folder.Path, "fetched.txt"), _library, 6)), new Cards(typeLine), _renderer, _library,
            new ScryfallSets(FakeScryfall.Api(new FakeWeb(_ => FakeScryfall.Json(new { data = Array.Empty<object>() }))), new HashSet<string>(), Path.Combine(_folder.Path, "sets.json")));

    private static FakeWeb Api(string crop = Crop) => new(_ =>
    {
        var card = FakeScryfall.Card("Mossy Hollow");
        (card["artist"], card["image_uris"]) = ("A | Painter", new JsonObject { ["art_crop"] = crop });
        return FakeScryfall.Json(card);
    });

    private static ArtRef Saved(string style, string rest = "") => new(ArtKind.Frame, $"{style}|{Art}|Painter|Mossy Hollow|khm-m{rest}", "A frame");

    private static ArtRef Print(string label) =>
        new(ArtKind.Scryfall, $"https://cards.scryfall.io/grid/front/8/a/{Printing}.webp?1 https://cards.scryfall.io/png/front/8/a/{Printing}.png?1", label);

    [Theory]
    [InlineData("Creature", "Kaldheim #1", "real-modern")]
    [InlineData("Creature", "Borderless · Kaldheim #1", "real-borderless")]
    [InlineData("Creature", "Extended art, Foil · Kaldheim #1", "real-extended")]
    [InlineData("Enchantment — Saga", "Kaldheim #1", "real-saga")]
    [InlineData("Token Creature — Elf", "Kaldheim #1", "real-token")]
    public async Task A_card_opens_in_the_frame_its_printing_has(string type, string label, string style)
    {
        var api = Api();
        var face = await Finder(api, type).FaceAsync("Mossy Hollow", Print(label), Cancel);
        Assert.Equal((style, "A | Painter", "Art by A | Painter (Scryfall)"), (face.Style, face.Artist, face.ArtName));
        Assert.True(face.Crop.IsAutomatic);
        Assert.True(_library.Contains(face.ArtKey!));
        Assert.Equal($"/cards/{Printing}", Assert.Single(api.Requests).AbsolutePath);
    }

    [Fact]
    public async Task Without_a_printing_the_usual_one_is_used()
    {
        var api = Api();
        Assert.Equal("real-modern", (await Finder(api).FaceAsync("Mossy Hollow", null, Cancel)).Style);
        Assert.Equal("?exact=Mossy%20Hollow", api.Requests[^1].Query);
    }

    [Fact]
    public async Task Frames_chosen_before_Scryfall_changed_its_pictures_use_the_new_ones()
    {
        var finder = Finder(Api());
        await finder.FetchPreviewAsync(new ArtRef(ArtKind.Frame, $"real-modern|{Crop}|Painter|Mossy Hollow", "Modern"), Cancel);
        Assert.Equal(Crop.Replace("art_crop", "art").Replace(".jpg", ".webp"), Assert.Single(_images.Requests).AbsoluteUri);
    }

    // Projects saved before the card editor had the frames hold these keys.
    [Fact]
    public async Task Every_key_ever_saved_can_still_be_read()
    {
        var api = Api();
        var finder = Finder(api);
        foreach (var key in new[] { $"real-1997|{Crop}|Painter|Mossy Hollow", $"real-1997|{Art}|Painter|Mossy Hollow|../x" })
        {
            var old = await finder.FaceAsync("Mossy Hollow", new ArtRef(ArtKind.Frame, key, "1997 frame"), Cancel);
            Assert.Equal(("real-1997", "Painter", ""), (old.Style, old.Artist, old.SetSymbol));
        }
        Assert.Equal("khm-m", (await finder.FaceAsync("Mossy Hollow", Saved("real-1997"), Cancel)).SetSymbol);

        var moved = (await finder.FaceAsync("Mossy Hollow", Saved("real-borderless", "|0.5,0.25,1.1235"), Cancel)).Crop;
        Assert.Equal((false, .5, .25, 1.1235), (moved.IsAutomatic, moved.Zoom, moved.X, moved.Y));
        Assert.NotEqual((await finder.FetchPreviewAsync(Saved("real-borderless"), Cancel)).PreviewKey, (await finder.FetchPreviewAsync(Saved("real-borderless", "|0.5,0.25,1.1235"), Cancel)).PreviewKey);
        Assert.Empty(api.Requests);
    }

    [Theory]
    [InlineData("1,2")]
    [InlineData("NaN,.5,.5")]
    [InlineData("x")]
    public async Task A_damaged_position_is_left_out(string crop) =>
        Assert.True((await Finder(Api()).FaceAsync("Mossy Hollow", Saved("real-modern", $"|{crop}"), Cancel)).Crop is { IsAutomatic: true, IsCut: false });

    [Fact]
    public async Task A_frame_is_drawn_small_for_the_screen_and_sharp_for_print()
    {
        var finder = Finder(Api());
        var art = Saved("real-1997");

        art = await finder.FetchPreviewAsync(art, Cancel);
        Assert.False(art.IsReadyToPrint);
        art = await finder.PullFullSizeAsync(art, Cancel);
        Assert.True(art.IsReadyToPrint);
        Assert.Equal((601, 817), Size(art.PreviewKey!));
        Assert.Equal((2184, 2972), Size(art.LibraryKey!));
    }

    [Fact]
    public async Task A_picture_of_ones_own_is_only_taken_from_the_library()
    {
        var finder = Finder(Api());
        var picture = await _library.AddAsync(new MemoryStream(Picture()), Cancel);
        ArtRef Own(string key) => new(ArtKind.Frame, $"real-1997|own:{key}||Mossy Hollow|", "1997 frame");

        Assert.NotNull((await finder.PullFullSizeAsync(Own(picture), Cancel)).LibraryKey);
        var face = await finder.FaceAsync("Mossy Hollow", Own(picture), Cancel);
        Assert.Equal(("real-1997", picture, null), (face.Style, face.ArtKey, face.ArtName));
        Assert.Empty(_images.Requests);

        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(Own(new string('a', 64)), Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(Own("../../secret"), Cancel));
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
    public async Task A_card_without_known_text_or_art_is_explained()
    {
        await Assert.ThrowsAsync<OutsideServiceException>(() => Finder(Api()).FaceAsync("Unknown", null, Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => Finder(Api("https://example.com/art.jpg")).FaceAsync("Mossy Hollow", null, Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => Finder(new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).FaceAsync("Mossy Hollow", null, Cancel));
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

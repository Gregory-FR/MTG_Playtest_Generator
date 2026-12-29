using System.Net;
using System.Text.Json.Nodes;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Services.Drives;
using Playtest.Services.Images;
using Playtest.Services.Scryfall;
using Playtest.Services.Tests.Images;
using Playtest.Services.Tests.Web;
using Playtest.Services.Web;
using SkiaSharp;

namespace Playtest.Services.Tests.Scryfall;

public sealed class ScryfallArtTests : IDisposable
{
    private const string Images = "https://cards.scryfall.io/";

    private readonly TempFolder _folder = new();
    private readonly FileImageLibrary _library;

    public ScryfallArtTests() => _library = new FileImageLibrary(_folder.Path, new WorkerImageSanitizer());

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private ScryfallArt Finder(FakeWeb? api = null, FakeWeb? images = null)
    {
        var none = new FakeWeb(_ => throw new InvalidOperationException("Nothing should be asked here."));
        return new ScryfallArt(FakeScryfall.Api(api ?? none), new ScryfallPictures(new AllowedHttp([ScryfallArt.ImageHost], images ?? none), _library, new FetchedImages(Path.Combine(_folder.Path, "fetched.txt"))), _library);
    }

    private static JsonObject Printing(string set, string number, params string[] sizes)
    {
        var card = FakeScryfall.Card("Forest");
        (card["set_name"], card["collector_number"]) = (set, number);
        card["image_uris"] = Sizes(sizes);
        return card;
    }

    private static JsonObject Sizes(params string[] sizes) =>
        new(sizes.Select(s => KeyValuePair.Create<string, JsonNode?>(s, Images + s + ".webp?1")));

    private async Task<ArtOption> Only(JsonObject card, string name = "Forest") =>
        Assert.Single(await Finder(new FakeWeb(_ => FakeScryfall.Json(new { data = new[] { card } }))).FindAsync(name, Cancel));

    [Theory]
    [InlineData("Swords to Plowshares", "Real")]
    [InlineData("Emeritus of Truce", "Other")]
    [InlineData("Emeritus of Truce // Swords to Plowshares", "Other")]
    public async Task A_card_that_only_has_the_name_on_its_second_half_is_left_out(string asked, string set)
    {
        var real = Printing("Real", "1", "png");
        real["name"] = "Swords to Plowshares";
        var other = Printing("Other", "2", "png");
        other["name"] = "Emeritus of Truce // Swords to Plowshares";
        other["card_faces"] = new JsonArray(new JsonObject { ["name"] = "Emeritus of Truce" }, new JsonObject { ["name"] = "Swords to Plowshares" });
        var data = asked == "Swords to Plowshares" ? new[] { other, real } : [other];

        var options = await Finder(new FakeWeb(_ => FakeScryfall.Json(new { data }))).FindAsync(asked, Cancel);
        Assert.Equal([$"{set} #{(set == "Real" ? 1 : 2)}"], options.Select(o => o.Style));
    }

    [Theory]
    [InlineData("borderless", "2015", "showcase", false, "Showcase, Borderless · Set A #1")]
    [InlineData("black", "1997", null, false, "Retro frame · Set A #1")]
    [InlineData("black", "2015", "extendedart", false, "Extended art · Set A #1")]
    [InlineData("black", "2015", null, true, "Full art · Set A #1")]
    [InlineData("black", "2015", "legendary", false, "Set A #1")]
    public async Task An_unusual_frame_is_named(string border, string frame, string? effect, bool isFullArt, string expected)
    {
        var card = Printing("Set A", "1", "png");
        (card["border_color"], card["frame"], card["full_art"]) = (border, frame, isFullArt);
        if (effect is not null) card["frame_effects"] = new JsonArray(effect);
        Assert.Equal(expected, (await Only(card)).Style);
    }

    [Fact]
    public async Task All_pages_of_printings_are_listed()
    {
        var web = new FakeWeb(r => r.RequestUri!.Query.Contains("page=2")
            ? FakeScryfall.Json(new { has_more = false, data = new[] { Printing("Set B", "2", "png") } })
            : FakeScryfall.Json(new { has_more = true, next_page = "https://api.scryfall.com/cards/search?page=2", data = new[] { Printing("Set A", "1a", "png", "grid") } }));

        var options = await Finder(web).FindAsync("Forest", Cancel);

        Assert.Equal(["Set A #1a", "Set B #2"], options.Select(o => o.Style));
        Assert.All(options, o => Assert.Equal(("Scryfall", ArtKind.Scryfall, 300, false), (o.Source, o.Art.Kind, o.Dpi, o.NeedsFrame)));
        Assert.Equal("https://api.scryfall.com/cards/search?q=%21%22Forest%22&unique=prints", web.Requests[0].AbsoluteUri);
    }

    [Fact]
    public async Task A_next_page_somewhere_else_is_never_opened()
    {
        var web = new FakeWeb(_ => FakeScryfall.Json(new { has_more = true, next_page = "https://bad.example/", data = Array.Empty<object>() }));
        await Assert.ThrowsAsync<OutsideServiceException>(() => Finder(web).FindAsync("Forest", Cancel));
        Assert.Single(web.Requests);
    }

    [Fact]
    public async Task A_name_cannot_change_the_search()
    {
        var web = new FakeWeb(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        Assert.Empty(await Finder(web).FindAsync("x\" or t:land & y=1", Cancel));
        Assert.Equal("?q=!\"x or t:land & y=1\"&unique=prints", Uri.UnescapeDataString(web.Requests[0].Query));
        Assert.Contains("%26%20y%3D1", web.Requests[0].Query);
    }

    [Theory]
    [InlineData("grid,display,normal,png,large", "grid", "png", 300)]
    [InlineData("small,normal,large", "normal", "large", 271)]
    [InlineData("thumb,display,large", "display", "display", null)]
    [InlineData("png", "png", "png", 300)]
    public async Task The_best_available_sizes_are_used(string sizes, string preview, string full, int? dpi)
    {
        var option = await Only(Printing("Set", "1", sizes.Split(',')));
        Assert.Equal($"{Images}{preview}.webp?1 {Images}{full}.webp?1", option.Art.Key);
        Assert.Equal(dpi, option.Dpi);
    }

    [Fact]
    public async Task Each_side_of_a_double_faced_card_uses_its_own_image()
    {
        JsonObject Card() => new()
        {
            ["name"] = "Day // Night", ["layout"] = "transform", ["set_name"] = "S", ["collector_number"] = "1",
            ["card_faces"] = new JsonArray(
                new JsonObject { ["name"] = "Day", ["image_uris"] = new JsonObject { ["png"] = Images + "day.png" } },
                new JsonObject { ["name"] = "Night", ["image_uris"] = new JsonObject { ["png"] = Images + "night.png" } }),
        };
        Assert.Contains("day.png", (await Only(Card(), "Day // Night")).Art.Key);
        Assert.Contains("day.png", (await Only(Card(), "Day")).Art.Key);
        Assert.Contains("night.png", (await Only(Card(), "Night")).Art.Key);
    }

    [Fact]
    public async Task Printings_without_a_usable_image_are_left_out()
    {
        var placeholder = Printing("A", "1", "png");
        placeholder["image_status"] = "placeholder";
        var elsewhere = Printing("B", "1");
        elsewhere["image_uris"] = new JsonObject { ["png"] = "https://bad.example/x.png" };
        var web = new FakeWeb(_ => FakeScryfall.Json(new { data = new[] { placeholder, elsewhere, FakeScryfall.Card("Forest") } }));
        Assert.Empty(await Finder(web).FindAsync("Forest", Cancel));
    }

    [Fact]
    public async Task Preview_and_full_size_are_checked_and_stored_only_when_asked_for()
    {
        var images = new FakeWeb(r => new HttpResponseMessage
        {
            Content = new ByteArrayContent(TestImages.Make(SKEncodedImageFormat.Webp, r.RequestUri!.AbsolutePath == "/small" ? 30 : 60)),
        });
        var finder = Finder(images: images);
        var art = new ArtRef(ArtKind.Scryfall, $"{Images}small {Images}big", "S");
        Assert.True(finder.Handles(art));
        Assert.False(finder.Handles(ArtRef.PlainBack));

        art = await finder.FetchPreviewAsync(art, Cancel);
        Assert.False(art.IsReadyToPrint);
        Assert.True(_library.Contains(art.PreviewKey!));
        Assert.Equal("/small", Assert.Single(images.Requests).AbsolutePath);

        art = await finder.PullFullSizeAsync(art, Cancel);
        Assert.True(art.IsReadyToPrint);
        Assert.True(_library.Contains(art.LibraryKey!));

        await finder.FetchPreviewAsync(art, Cancel);
        await finder.PullFullSizeAsync(art, Cancel);
        Assert.Equal(2, images.Requests.Count); // already here, so not fetched again
    }

    [Fact]
    public async Task The_Magic_back_has_one_size_so_one_download_makes_it_ready_to_print()
    {
        var images = new FakeWeb(_ => new HttpResponseMessage { Content = new ByteArrayContent(TestImages.Make(SKEncodedImageFormat.Png, 63, 88)) });
        var back = await Finder(images: images).FetchPreviewAsync(CardBacks.Magic, Cancel);
        Assert.True(back.IsReadyToPrint);
        Assert.Equal(back.LibraryKey, back.PreviewKey);
        Assert.Equal("https://cards.scryfall.io/back.png", Assert.Single(images.Requests).AbsoluteUri);
    }

    [Fact]
    public async Task Art_looked_at_before_isnt_downloaded_again_after_a_restart()
    {
        var images = new FakeWeb(_ => new HttpResponseMessage { Content = new ByteArrayContent(TestImages.Make(SKEncodedImageFormat.Webp, 30)) });
        var art = new ArtRef(ArtKind.Scryfall, $"{Images}small {Images}big", "S");
        var first = await Finder(images: images).FetchPreviewAsync(art, Cancel);
        var second = await Finder(images: images).FetchPreviewAsync(art, Cancel);
        Assert.Equal(first.PreviewKey, second.PreviewKey);
        Assert.Single(images.Requests);

        File.Delete(Path.Combine(_folder.Path, first.PreviewKey + ".png"));
        await Finder(images: images).FetchPreviewAsync(art, Cancel);
        Assert.Equal(2, images.Requests.Count); // its picture was gone
    }

    [Theory]
    [InlineData("https://bad.example/a https://bad.example/b")]
    [InlineData("https://cards.scryfall.io/a https://bad.example/b")]
    [InlineData("http://cards.scryfall.io/a http://cards.scryfall.io/b")]
    [InlineData("https://cards.scryfall.io@bad.example/a https://cards.scryfall.io/b")]
    [InlineData("https://cards.scryfall.io/a")]
    [InlineData("")]
    public async Task Addresses_from_a_tampered_project_are_refused(string key)
    {
        var finder = Finder();
        var art = new ArtRef(ArtKind.Scryfall, key, "S");
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.FetchPreviewAsync(art, Cancel));
        await Assert.ThrowsAsync<OutsideServiceException>(() => finder.PullFullSizeAsync(art, Cancel));
    }

    [Fact]
    public async Task Something_that_is_not_an_image_is_rejected()
    {
        var images = new FakeWeb(_ => new HttpResponseMessage { Content = new StringContent("<html>") });
        var art = new ArtRef(ArtKind.Scryfall, $"{Images}a {Images}b", "S");
        await Assert.ThrowsAsync<ImageRejectedException>(() => Finder(images: images).PullFullSizeAsync(art, Cancel));
        Assert.Empty(_folder.Files);
    }
}

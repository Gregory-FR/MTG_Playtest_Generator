using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Services.Web;

namespace Playtest.Services.Scryfall;

/// <summary>
/// Offers a card in every real frame that suits it, around the art the card has now. The art comes from
/// Scryfall and the frame from the frame pack; the card is put together here.
/// </summary>
/// <param name="images">May contact only <see cref="ScryfallArt.ImageHost"/>.</param>
public sealed partial class FrameArt(ScryfallApi api, AllowedHttp images, ICardDatabase cards, ICustomCardRenderer renderer, IImageLibrary library, ScryfallSets sets) : IArtFinder, ICardRemaker, IDisposable
{
    private const double PreviewDpi = 220;
    private const long MaxImageBytes = 30 * 1024 * 1024;

    // The art's address to its key in the library. All the frames of a card share one picture.
    private readonly ConcurrentDictionary<string, string> _fetched = new();

    /// <summary>What a frame's key holds.</summary>
    /// <param name="Art">Scryfall's address for the art, or a picture of the person's own in the library.</param>
    private sealed partial record Plan(string Style, string Art, string Artist, string CardName, string SetSymbol)
    {
        private const char Between = '|';
        public const string Own = "own:";

        public string Key => string.Join(Between, Style, Art, Artist.Replace(Between, ' '), CardName.Replace(Between, ' '), SetSymbol);

        // It can come from someone else's project file, so it is checked every time.
        public static Plan? Read(string key) =>
            key.Split(Between) is [var style, var address, var artist, var name, .. var rest] && rest.Length <= 1 && Source(address) is { } art
                ? new Plan(style, art, artist, name, rest is [var symbol] && Symbol().IsMatch(symbol) ? symbol : "") : null; // frames chosen before there were symbols have none

        private static string? Source(string text) =>
            text.StartsWith(Own, StringComparison.Ordinal) ? text : ScryfallArt.ImageAddress(Renewed(text))?.AbsoluteUri;

        /// <summary>Scryfall takes its older art pictures away after 1 January 2027. The newer ones have the same address but for this.</summary>
        public static string Renewed(string address) => address.Replace("/art_crop/", "/art/").Replace(".jpg", address.Contains("/art_crop/") ? ".webp" : ".jpg");

        [GeneratedRegex(@"\A[a-z0-9]{2,16}-[curms]\z")]
        private static partial Regex Symbol();
    }

    /// <summary>The symbol a chosen frame was given.</summary>
    internal static string? SymbolOf(ArtRef art) => art.Kind == ArtKind.Frame && Plan.Read(art.Key) is { SetSymbol.Length: > 0 } plan ? plan.SetSymbol : null;

    public int Order => 200;

    public bool Handles(ArtRef art) => art.Kind == ArtKind.Frame;

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) => FindAsync(cardName, null, cancel);

    public async Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        if (await FaceAsync(cardName, cancel) is not { } face) return [];
        if (await ArtOfAsync(cardName, current, cancel) is not var (art, artist, symbol)) return [];

        var (width, height) = await SizeAsync(await FetchArtAsync(art, cancel), cancel);
        return [.. renderer.RealStylesFor(face)
            .Select(s => new ArtOption(
                new ArtRef(ArtKind.Frame, new Plan(s.Id, art, artist, cardName, symbol).Key, $"{s.Name} frame"), $"{s.Name} frame",
                art.StartsWith(Plan.Own, StringComparison.Ordinal) ? "Your own picture" : artist.Length == 0 ? "Real frame" : $"Art by {artist}")
            {
                Dpi = renderer.ArtDpi(face with { Style = s.Id }, width, height),
            })];
    }

    public async Task<ArtRef> FullArtAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var style = renderer.FullArtStyle(face) ?? throw new OutsideServiceException(FrameStyleIds.NoFullArt);
        var (art, artist, symbol) = await NeededArtAsync(cardName, current, cancel);
        return RefFor(style, new Plan(style.Id, art, artist, cardName, symbol));
    }

    public async Task<ArtRef> WithPictureAsync(string cardName, ArtRef? current, string picture, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var style = StyleNow(face, current) ?? renderer.FullArtStyle(face) ?? renderer.RealStylesFor(face).FirstOrDefault()
            ?? throw new OutsideServiceException("There's no real frame for this kind of card.");
        var symbol = current is null ? null : await sets.OfArtAsync(current, cancel);
        return RefFor(style, new Plan(style.Id, Plan.Own + picture, "", cardName, symbol ?? await sets.ForAsync(face.SetSymbol, cancel)));
    }

    public async Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var (art, artist, symbol) = await NeededArtAsync(cardName, current, cancel);
        var style = (StyleNow(face, current) ?? renderer.RealStylesFor(face).FirstOrDefault())?.Id ?? face.Style;
        return face with
        {
            Style = style,
            Artist = artist, SetSymbol = symbol, ArtKey = await FetchArtAsync(art, cancel), Crop = CropFor(style, art),
        };
    }

    /// <summary>Scryfall's art was already cut to suit an ordinary frame. Anything else has to be fitted.</summary>
    private ArtCrop CropFor(string style, string art) =>
        art.StartsWith(Plan.Own, StringComparison.Ordinal) || renderer.Styles.Any(s => s.Id == style && s.IsFullArt) ? ArtCrop.Automatic : ArtCrop.Default;

    private static ArtRef RefFor(FrameStyleInfo style, Plan plan) => new(ArtKind.Frame, plan.Key, $"{style.Name} frame");

    /// <summary>The real frame the card was given earlier, if any.</summary>
    private FrameStyleInfo? StyleNow(CustomFace face, ArtRef? current) =>
        current is { Kind: ArtKind.Frame } && Plan.Read(current.Key) is { } plan ? renderer.RealStylesFor(face).FirstOrDefault(s => s.Id == plan.Style) : null;

    private async Task<CustomFace> NeededFaceAsync(string cardName, CancellationToken cancel) =>
        await FaceAsync(cardName, cancel) ?? throw new OutsideServiceException($"No real card called {cardName} was found, so its text isn't known.");

    private async Task<(string Art, string Artist, string SetSymbol)> NeededArtAsync(string cardName, ArtRef? current, CancellationToken cancel) =>
        await ArtOfAsync(cardName, current, cancel) ?? throw new OutsideServiceException($"Scryfall has no art for {cardName}.");

    public async Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default) =>
        art.PreviewKey is { } have && library.Contains(have) ? art : art with { PreviewKey = await DrawAsync(art, PreviewDpi, cancel) };

    public async Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default) =>
        art.LibraryKey is { } have && library.Contains(have) ? art : art with { LibraryKey = await DrawAsync(art, ICustomCardRenderer.PrintDpi, cancel) };

    private async Task<string> DrawAsync(ArtRef art, double dpi, CancellationToken cancel)
    {
        if (Plan.Read(art.Key) is not { } plan || await FaceAsync(plan.CardName, cancel) is not { } face)
            throw new OutsideServiceException("This frame can't be drawn any more. Choose the art again.");
        var drawn = await renderer.DrawAsync(face with { Style = plan.Style, Artist = plan.Artist, SetSymbol = plan.SetSymbol, ArtKey = await FetchArtAsync(plan.Art, cancel), Crop = CropFor(plan.Style, plan.Art) }, dpi, cancel);
        return await library.AddAsync(new MemoryStream(drawn.Png), cancel);
    }

    private async Task<CustomFace?> FaceAsync(string cardName, CancellationToken cancel) =>
        (await cards.FindAsync([cardName], cancel)).Found.GetValueOrDefault(cardName) is { } real ? CustomCard.Create().StartFrom(real).Front : null;

    private async Task<(string Art, string Artist, string SetSymbol)?> ArtOfAsync(string cardName, ArtRef? current, CancellationToken cancel) =>
        current is { Kind: ArtKind.Frame } && Plan.Read(current.Key) is { } plan ? (plan.Art, plan.Artist, plan.SetSymbol) : await FindArtAsync(cardName, current, cancel);

    /// <summary>The art without its frame, from the printing the card uses now or else from the usual one.</summary>
    private async Task<(string Art, string Artist, string SetSymbol)?> FindArtAsync(string cardName, ArtRef? current, CancellationToken cancel)
    {
        var page = current is not null && ScryfallArt.PrintingOf(current) is { } id ? $"{id:D}" : $"named?exact={Uri.EscapeDataString(cardName)}";
        using var answer = await api.AskAsync(() => new HttpRequestMessage(HttpMethod.Get, new Uri($"https://{ScryfallApi.Host}/cards/{page}")), cancel);
        if (answer is null) return null;
        try
        {
            var card = answer.RootElement;
            var asked = CardNames.Key(cardName);
            var faces = ScryfallJson.Faces(card);
            var face = faces.FirstOrDefault(f => CardNames.Key(ScryfallJson.Text(f, "name") ?? "") == asked, faces[0]);
            var holder = face.TryGetProperty("image_uris", out _) ? face : card;
            return holder.TryGetProperty("image_uris", out var sizes) && sizes.ValueKind == JsonValueKind.Object &&
                (ScryfallArt.ImageAddress(ScryfallJson.Text(sizes, "art")) ?? ScryfallArt.ImageAddress(ScryfallJson.Text(sizes, "art_crop") is { } old ? Plan.Renewed(old) : null)) is { } art
                ? (art.AbsoluteUri, ScryfallJson.Text(face, "artist") ?? ScryfallJson.Text(card, "artist") ?? "", await sets.ForAsync(ScryfallJson.SetSymbol(card), cancel)) : null;
        }
        catch (InvalidOperationException e)
        {
            throw ScryfallApi.Unreadable(e);
        }
    }

    private async Task<string> FetchArtAsync(string address, CancellationToken cancel)
    {
        if (address.StartsWith(Plan.Own, StringComparison.Ordinal))
            return library.Contains(address[Plan.Own.Length..]) ? address[Plan.Own.Length..]
                : throw new OutsideServiceException("The picture on this card isn't on this PC. Choose it again.");
        if (_fetched.TryGetValue(address, out var have) && library.Contains(have)) return have;
        using var response = await images.GetAsync(new Uri(address), cancel);
        var file = await WebBody.ReadAsync(response, "Scryfall", MaxImageBytes, cancel) ?? throw new ImageRejectedException(ImageRejection.FileTooLarge);
        return _fetched[address] = await library.AddAsync(new MemoryStream(file), cancel);
    }

    private async Task<(int Width, int Height)> SizeAsync(string key, CancellationToken cancel)
    {
        await using var stream = library.OpenRead(key);
        var start = new byte[64];
        var read = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancel);
        return ImageHeader.TryRead(start.AsSpan(0, read)) is { } image ? (image.Width, image.Height) : throw new ImageRejectedException(ImageRejection.NotAnImage);
    }

    public void Dispose() => images.Dispose();
}

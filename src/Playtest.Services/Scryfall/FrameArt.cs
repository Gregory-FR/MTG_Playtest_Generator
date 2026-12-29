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
public sealed partial class FrameArt(ScryfallApi api, AllowedHttp images, ICardDatabase cards, ICustomCardRenderer renderer, IImageLibrary library, ScryfallSets sets) : IArtFinder, IDisposable
{
    private const double PreviewDpi = 220;
    private const long MaxImageBytes = 30 * 1024 * 1024;

    // The art's address to its key in the library. All the frames of a card share one picture.
    private readonly ConcurrentDictionary<Uri, string> _fetched = new();

    /// <summary>What a frame's key holds.</summary>
    private sealed partial record Plan(string Style, Uri Art, string Artist, string CardName, string SetSymbol)
    {
        private const char Between = '|';

        public string Key => string.Join(Between, Style, Art.AbsoluteUri, Artist.Replace(Between, ' '), CardName.Replace(Between, ' '), SetSymbol);

        // It can come from someone else's project file, so the address is checked every time.
        public static Plan? Read(string key) =>
            key.Split(Between) is [var style, var address, var artist, var name, .. var rest] && rest.Length <= 1 && ScryfallArt.ImageAddress(Renewed(address)) is { } art
                ? new Plan(style, art, artist, name, rest is [var symbol] && Symbol().IsMatch(symbol) ? symbol : "") : null; // frames chosen before there were symbols have none

        /// <summary>Scryfall takes its older art pictures away after 1 January 2027. The newer ones have the same address but for this.</summary>
        public static string Renewed(string address) => address.Replace("/art_crop/", "/art/").Replace(".jpg", address.Contains("/art_crop/") ? ".webp" : ".jpg");

        [GeneratedRegex(@"\A[a-z0-9]{2,16}-[curms]\z")]
        private static partial Regex Symbol();
    }

    public int Order => 200;

    public bool Handles(ArtRef art) => art.Kind == ArtKind.Frame;

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) => FindAsync(cardName, null, cancel);

    public async Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        if (await FaceAsync(cardName, cancel) is not { } face) return [];
        var chosen = current is { Kind: ArtKind.Frame } && Plan.Read(current.Key) is { } plan ? (plan.Art, plan.Artist, plan.SetSymbol) : await FindArtAsync(cardName, current, cancel);
        if (chosen is not var (art, artist, symbol)) return [];

        var (width, height) = await SizeAsync(await FetchArtAsync(art, cancel), cancel);
        // Planeswalkers, sagas and tokens have frames of their own. A land uses the same ones as everything else.
        var kind = FrameStyleIds.For(face.TypeLine) is var id and not FrameStyleIds.Land and not FrameStyleIds.Standard ? id : null;
        return [.. renderer.Styles
            .Where(s => s.IsReal && s.OnlyFor == kind && renderer.Suits(face, s.Id))
            .Select(s => new ArtOption(
                new ArtRef(ArtKind.Frame, new Plan(s.Id, art, artist, cardName, symbol).Key, $"{s.Name} frame"), $"{s.Name} frame",
                artist.Length == 0 ? "Real frame" : $"Art by {artist}")
            {
                Dpi = renderer.ArtDpi(face with { Style = s.Id }, width, height),
            })];
    }

    public async Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default) =>
        art.PreviewKey is { } have && library.Contains(have) ? art : art with { PreviewKey = await DrawAsync(art, PreviewDpi, cancel) };

    public async Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default) =>
        art.LibraryKey is { } have && library.Contains(have) ? art : art with { LibraryKey = await DrawAsync(art, ICustomCardRenderer.PrintDpi, cancel) };

    private async Task<string> DrawAsync(ArtRef art, double dpi, CancellationToken cancel)
    {
        if (Plan.Read(art.Key) is not { } plan || await FaceAsync(plan.CardName, cancel) is not { } face)
            throw new OutsideServiceException("This frame can't be drawn any more. Choose the art again.");
        var drawn = await renderer.DrawAsync(face with { Style = plan.Style, Artist = plan.Artist, SetSymbol = plan.SetSymbol, ArtKey = await FetchArtAsync(plan.Art, cancel) }, dpi, cancel);
        return await library.AddAsync(new MemoryStream(drawn.Png), cancel);
    }

    private async Task<CustomFace?> FaceAsync(string cardName, CancellationToken cancel) =>
        (await cards.FindAsync([cardName], cancel)).Found.GetValueOrDefault(cardName) is { } real ? CustomCard.Create().StartFrom(real).Front : null;

    /// <summary>The art without its frame, from the printing the card uses now or else from the usual one.</summary>
    private async Task<(Uri Art, string Artist, string SetSymbol)?> FindArtAsync(string cardName, ArtRef? current, CancellationToken cancel)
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
                ? (art, ScryfallJson.Text(face, "artist") ?? ScryfallJson.Text(card, "artist") ?? "", await SetSymbolAsync(card, cancel)) : null;
        }
        catch (InvalidOperationException e)
        {
            throw ScryfallApi.Unreadable(e);
        }
    }

    private async Task<string> SetSymbolAsync(JsonElement card, CancellationToken cancel)
    {
        var rarity = ScryfallJson.Text(card, "rarity") switch { "common" => "c", "uncommon" => "u", "rare" => "r", "mythic" => "m", _ => "s" };
        // Until Exodus, in June 1998, every symbol was printed in black.
        if (string.CompareOrdinal(ScryfallJson.Text(card, "released_at") ?? "2", "1998-06") < 0) rarity = "c";
        return ScryfallJson.Text(card, "set") is { } set ? $"{await sets.IconAsync(set, cancel)}-{rarity}" : "";
    }

    private async Task<string> FetchArtAsync(Uri address, CancellationToken cancel)
    {
        if (_fetched.TryGetValue(address, out var have) && library.Contains(have)) return have;
        using var response = await images.GetAsync(address, cancel);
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

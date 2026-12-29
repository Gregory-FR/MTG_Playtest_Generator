using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Services.Scryfall;

/// <summary>
/// Offers a card in every real frame that suits it, around the art the card has now. The art comes from
/// Scryfall and the frame from the frame pack; the card is put together here.
/// </summary>
public sealed class FrameArt(ScryfallApi api, ScryfallPictures pictures, ICardDatabase cards, ICustomCardRenderer renderer, IImageLibrary library, ScryfallSets sets) : IArtFinder, ICardRemaker
{
    private const double PreviewDpi = 220;

    /// <summary>The size of a drawn preview in pixels, which nothing else in the library has.</summary>
    internal static (int Width, int Height) PreviewSize { get; } = (
        ArtGeometry.Pixels(CardFormat.Standard.WidthMm + 2 * ArtGeometry.MpcBleedMm, PreviewDpi),
        ArtGeometry.Pixels(CardFormat.Standard.HeightMm + 2 * ArtGeometry.MpcBleedMm, PreviewDpi));

    public int Order => 200;

    public bool Handles(ArtRef art) => art.Kind == ArtKind.Frame;

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) => FindAsync(cardName, null, cancel);

    public async Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        if (await FaceAsync(cardName, cancel) is not { } face) return [];
        if (await ArtOfAsync(cardName, current, cancel) is not { } art) return [];

        var (width, height) = await SizeAsync(await FetchArtAsync(art, cancel), cancel);
        return [.. renderer.RealStylesFor(face)
            .Select(s => new ArtOption(
                RefFor(s, art, cardName), $"{s.Name} frame",
                art.OwnPicture is not null ? "Your own picture" : art.Artist.Length == 0 ? "Real frame" : $"Art by {art.Artist}")
            {
                Dpi = renderer.ArtDpi(face with { Style = s.Id }, width, height),
            })];
    }

    public async Task<ArtRef> FullArtAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var style = renderer.FullArtStyle(face) ?? throw new OutsideServiceException(FrameStyleIds.NoFullArt);
        return RefFor(style, await NeededArtAsync(cardName, current, cancel), cardName);
    }

    public async Task<ArtRef> WithPictureAsync(string cardName, ArtRef? current, string picture, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var style = StyleNow(face, current) ?? renderer.FullArtStyle(face) ?? renderer.RealStylesFor(face).FirstOrDefault()
            ?? throw new OutsideServiceException("There's no real frame for this kind of card.");
        var symbol = current is null ? null : await sets.OfArtAsync(current, cancel);
        return RefFor(style, Artwork.Of(picture, symbol ?? await sets.ForAsync(face.SetSymbol, cancel)), cardName);
    }

    public async Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var art = await NeededArtAsync(cardName, current, cancel);
        return await DressAsync(face, (StyleNow(face, current) ?? renderer.RealStylesFor(face).FirstOrDefault())?.Id ?? face.Style, art, cancel);
    }

    private async Task<CustomFace> DressAsync(CustomFace face, string style, Artwork art, CancellationToken cancel) => face with
    {
        Style = style,
        Artist = art.Artist,
        SetSymbol = art.SetSymbol,
        ArtKey = await FetchArtAsync(art, cancel),
        // Scryfall's art was already cut to suit an ordinary frame. Anything else has to be fitted.
        Crop = art.OwnPicture is not null || renderer.Styles.Any(s => s.Id == style && s.IsFullArt) ? ArtCrop.Automatic : ArtCrop.Default,
    };

    private static ArtRef RefFor(FrameStyleInfo style, Artwork art, string cardName) =>
        new(ArtKind.Frame, new FrameKey(style.Id, art, cardName).ToString(), $"{style.Name} frame");

    /// <summary>The real frame the card was given earlier, if any.</summary>
    private FrameStyleInfo? StyleNow(CustomFace face, ArtRef? current) =>
        FrameKey.Read(current) is { } key ? renderer.RealStylesFor(face).FirstOrDefault(s => s.Id == key.Style) : null;

    private async Task<CustomFace> NeededFaceAsync(string cardName, CancellationToken cancel) =>
        await FaceAsync(cardName, cancel) ?? throw new OutsideServiceException($"No real card called {cardName} was found, so its text isn't known.");

    private async Task<Artwork> NeededArtAsync(string cardName, ArtRef? current, CancellationToken cancel) =>
        await ArtOfAsync(cardName, current, cancel) ?? throw new OutsideServiceException($"Scryfall has no art for {cardName}.");

    public async Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default) =>
        art.PreviewKey is { } have && library.Contains(have) ? art : art with { PreviewKey = await DrawAsync(art, PreviewDpi, cancel) };

    public async Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default) =>
        art.LibraryKey is { } have && library.Contains(have) ? art : art with { LibraryKey = await DrawAsync(art, ICustomCardRenderer.PrintDpi, cancel) };

    private async Task<string> DrawAsync(ArtRef art, double dpi, CancellationToken cancel)
    {
        if (FrameKey.Read(art) is not { } key || await FaceAsync(key.CardName, cancel) is not { } face)
            throw new OutsideServiceException("This frame can't be drawn any more. Choose the art again.");
        face = await DressAsync(face, key.Style, key.Art, cancel);
        var drawn = await renderer.DrawAsync(face, dpi, cancel);
        if (!library.Contains(face.ArtKey!)) // tidied away just before it was needed, so the card may have been drawn without it
            drawn = await renderer.DrawAsync(face with { ArtKey = await FetchArtAsync(key.Art, cancel) }, dpi, cancel);
        return await library.AddAsync(new MemoryStream(drawn.Png), cancel);
    }

    private async Task<CustomFace?> FaceAsync(string cardName, CancellationToken cancel) =>
        (await cards.FindAsync([cardName], cancel)).Found.GetValueOrDefault(cardName) is { } real ? CustomCard.Create().StartFrom(real).Front : null;

    private async Task<Artwork?> ArtOfAsync(string cardName, ArtRef? current, CancellationToken cancel) =>
        FrameKey.Read(current)?.Art ?? await FindArtAsync(cardName, current, cancel);

    /// <summary>The art without its frame, from the printing the card uses now or else from the usual one.</summary>
    private async Task<Artwork?> FindArtAsync(string cardName, ArtRef? current, CancellationToken cancel)
    {
        var page = current is not null && ScryfallArt.PrintingOf(current) is { } id ? $"cards/{id:D}" : $"cards/named?exact={Uri.EscapeDataString(cardName)}";
        return await api.GetAsync(page, card => ReadArt(card, cardName), cancel) is { } found
            ? found with { SetSymbol = await sets.ForAsync(found.SetSymbol, cancel) } : null;
    }

    private static Artwork? ReadArt(JsonElement card, string cardName)
    {
        var face = ScryfallJson.FaceNamed(card, cardName);
        return ScryfallJson.Images(card, face) is { } sizes &&
            (ScryfallArt.ArtAddress(ScryfallJson.Text(sizes, "art")) ?? ScryfallArt.ArtAddress(ScryfallJson.Text(sizes, "art_crop"))) is { } address
            ? new Artwork(address.AbsoluteUri, ScryfallJson.Text(face, "artist") ?? ScryfallJson.Text(card, "artist") ?? "", ScryfallJson.SetSymbol(card)) : null;
    }

    private async Task<string> FetchArtAsync(Artwork art, CancellationToken cancel)
    {
        if (art.OwnPicture is not { } picture)
            return await pictures.GetAsync(new Uri(art.Address), cancel); // all the frames of a card share one picture
        return library.Contains(picture) ? picture : throw new OutsideServiceException("The picture on this card isn't on this PC. Choose it again.");
    }

    private async Task<(int Width, int Height)> SizeAsync(string key, CancellationToken cancel)
    {
        await using var stream = library.OpenRead(key);
        var start = new byte[64];
        var read = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancel);
        return ImageHeader.TryRead(start.AsSpan(0, read)) is { } image ? (image.Width, image.Height) : throw new ImageRejectedException(ImageRejection.NotAnImage);
    }
}

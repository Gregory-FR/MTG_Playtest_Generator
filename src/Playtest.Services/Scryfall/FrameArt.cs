using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Services.Scryfall;

/// <summary>Puts a card's art in a real frame.</summary>
public sealed class FrameArt(ScryfallApi api, ScryfallPictures pictures, ICardDatabase cards, ICustomCardRenderer renderer, IImageLibrary library, ScryfallSets sets) : IArtFinder, ICardRemaker
{
    private const double PreviewDpi = 220;

    /// <summary>In pixels. Nothing else in the library has this size, so leftover previews can be told by it.</summary>
    internal static (int Width, int Height) PreviewSize { get; } = CardFormat.Standard.PixelSize(ArtGeometry.MpcBleedMm, PreviewDpi);

    public int Order => 200;

    public bool Handles(ArtRef art) => art.Kind == ArtKind.Frame;

    // Frames are chosen in the card editor. Cards from before that still have theirs.
    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) => Task.FromResult<IReadOnlyList<ArtOption>>([]);

    public async Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        var face = await NeededFaceAsync(cardName, cancel);
        var art = await NeededArtAsync(cardName, current, cancel);
        var now = FrameKey.Read(current);
        var fitting = renderer.RealStylesFor(face).ToArray();
        var style = fitting.FirstOrDefault(s => s.Id == now?.Style) ?? fitting.FirstOrDefault(s => IsPrintedIn(current, s)) ?? fitting.FirstOrDefault();
        return await DressAsync(face, style?.Id ?? face.Style, art, style?.Id == now?.Style ? now?.Crop : null, cancel);
    }

    private async Task<CustomFace> DressAsync(CustomFace face, string style, Artwork art, ArtCrop? crop, CancellationToken cancel) => face with
    {
        Style = style,
        Artist = art.Artist,
        SetSymbol = art.SetSymbol,
        ArtKey = await FetchArtAsync(art, cancel),
        ArtName = art.OwnPicture is not null ? null : art.Artist.Length == 0 ? "Scryfall" : $"Art by {art.Artist} (Scryfall)",
        Crop = crop ?? ArtCrop.Automatic,
    };

    // A printing's label starts with its treatment, such as "Borderless · Kaldheim #1".
    private static bool IsPrintedIn(ArtRef? printing, FrameStyleInfo style) => printing is { Kind: ArtKind.Scryfall } &&
        printing.Label.Split(" · ") is [var treatment, _, ..] && treatment.Split(", ").Contains(style.Name, StringComparer.OrdinalIgnoreCase);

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
        face = await DressAsync(face, key.Style, key.Art, key.Crop, cancel);
        var drawn = await renderer.DrawAsync(face, dpi, cancel);
        if (!library.Contains(face.ArtKey!)) // tidied away just before it was needed, so the card may have been drawn without it
            drawn = await renderer.DrawAsync(face with { ArtKey = await FetchArtAsync(key.Art, cancel) }, dpi, cancel);
        return await library.AddAsync(new MemoryStream(drawn.Png), cancel);
    }

    private async Task<CustomFace?> FaceAsync(string cardName, CancellationToken cancel) =>
        (await cards.FindAsync([cardName], cancel)).Found.GetValueOrDefault(cardName) is { } real ? CustomCard.Create().StartFrom(real).Front : null;

    private async Task<Artwork?> ArtOfAsync(string cardName, ArtRef? current, CancellationToken cancel) =>
        FrameKey.Read(current)?.Art ?? await FindArtAsync(cardName, current, cancel);

    /// <summary>From the printing the card uses, or else from the usual one.</summary>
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
            return await pictures.GetAsync(new Uri(art.Address), cancel);
        return library.Contains(picture) ? picture : throw new OutsideServiceException("The picture on this card isn't on this PC. Choose it again.");
    }
}

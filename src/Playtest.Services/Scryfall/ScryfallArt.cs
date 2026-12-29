using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Services.Web;

namespace Playtest.Services.Scryfall;

/// <summary>Offers every printing Scryfall knows of a card. Images are used whole, artist and copyright line included.</summary>
/// <param name="images">May contact only <see cref="ImageHost"/>.</param>
public sealed class ScryfallArt(ScryfallApi api, AllowedHttp images, IImageLibrary library) : IArtFinder, IDisposable
{
    public const string ImageHost = "cards.scryfall.io";

    private const int MaxPages = 20; // 175 printings each, far more than any card has
    private const long MaxImageBytes = 30 * 1024 * 1024;

    // Best first. Widths are listed only where Scryfall documents them.
    private static readonly string[] PreviewSizes = ["grid", "display", "normal"];
    private static readonly (string Name, int? Width)[] FullSizes = [("png", 744), ("display", null), ("large", 672)];

    // First, so a new card starts with its ordinary printing.
    public int Order => 0;

    public bool Handles(ArtRef art) => art.Kind == ArtKind.Scryfall;

    public async Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default)
    {
        var name = cardName.Replace("\"", "").Replace("\\", "").Trim(); // so a name can't change the search
        if (name.Length == 0) return [];

        var found = new List<(ArtOption Option, bool IsNamed)>();
        var page = new Uri($"https://{ScryfallApi.Host}/cards/search?q={Uri.EscapeDataString($"!\"{name}\"")}&unique=prints");
        for (var i = 0; i < MaxPages && page is not null; i++)
        {
            var address = page;
            using var answer = await api.AskAsync(() => new HttpRequestMessage(HttpMethod.Get, address), cancel);
            if (answer is null) break;
            try
            {
                found.AddRange(answer.RootElement.GetProperty("data").EnumerateArray()
                    .Select(card => (Option: ReadPrinting(card, cardName)!, IsNamed(card, cardName))).Where(p => p.Option is not null));
                page = answer.RootElement.TryGetProperty("has_more", out var more) && more.ValueKind == JsonValueKind.True &&
                    Uri.TryCreate(ScryfallJson.Text(answer.RootElement, "next_page"), UriKind.Absolute, out var next) ? next : null;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw ScryfallApi.Unreadable(e);
            }
        }

        // Scryfall also finds cards that only have this name on their second half. "Swords to Plowshares" is on
        // "Emeritus of Truce" too. Those are left out unless they are all there is.
        return [.. found.Where(p => p.IsNamed || !found.Exists(q => q.IsNamed)).Select(p => p.Option)];
    }

    private static bool IsNamed(JsonElement card, string askedFor)
    {
        var asked = CardNames.Key(askedFor);
        return asked == CardNames.Key(ScryfallJson.Text(card, "name") ?? "") ||
            asked == CardNames.Key(ScryfallJson.Text(ScryfallJson.Faces(card)[0], "name") ?? "");
    }

    public Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default) =>
        art.PreviewKey is { } have && library.Contains(have)
            ? Task.FromResult(art)
            : FetchAsync(art, a => a.Preview, (a, key) => a with { PreviewKey = key }, cancel);

    public Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default) =>
        art.LibraryKey is { } have && library.Contains(have)
            ? Task.FromResult(art)
            : FetchAsync(art, a => a.Full, (a, key) => a with { LibraryKey = key }, cancel);

    private async Task<ArtRef> FetchAsync(
        ArtRef art, Func<(Uri Preview, Uri Full), Uri> pick, Func<ArtRef, string, ArtRef> with, CancellationToken cancel)
    {
        var addresses = ReadKey(art.Key)
            ?? throw new OutsideServiceException("This art's address isn't one the app can use. Choose the art again.");
        using var response = await images.GetAsync(pick(addresses), cancel);
        var file = await WebBody.ReadAsync(response, "Scryfall", MaxImageBytes, cancel)
            ?? throw new ImageRejectedException(ImageRejection.FileTooLarge);
        return with(art, await library.AddAsync(new MemoryStream(file), cancel));
    }

    private static ArtOption? ReadPrinting(JsonElement card, string askedFor)
    {
        if (ScryfallJson.Text(card, "image_status") is "missing" or "placeholder")
            return null;

        // Each side of a double-faced card has its own images. Other cards have them on the card itself.
        var asked = CardNames.Key(askedFor);
        var faces = ScryfallJson.Faces(card);
        var face = faces.FirstOrDefault(f => CardNames.Key(ScryfallJson.Text(f, "name") ?? "") == asked, faces[0]);
        var holder = face.TryGetProperty("image_uris", out _) ? face : card;
        if (!holder.TryGetProperty("image_uris", out var sizes) || sizes.ValueKind != JsonValueKind.Object)
            return null;

        var preview = PreviewSizes.Select(s => ImageAddress(ScryfallJson.Text(sizes, s))).FirstOrDefault(a => a is not null);
        var (full, width) = FullSizes
            .Select(s => (Address: ImageAddress(ScryfallJson.Text(sizes, s.Name)), s.Width))
            .FirstOrDefault(s => s.Address is not null);
        if ((preview ?? full) is not { } small || (full ?? preview) is not { } large)
            return null;

        var printing = $"{ScryfallJson.Text(card, "set_name")} #{ScryfallJson.Text(card, "collector_number")}";
        var style = FrameName(card) is { } frame ? $"{frame} · {printing}" : printing;
        return new ArtOption(new ArtRef(ArtKind.Scryfall, $"{small.AbsoluteUri} {large.AbsoluteUri}", style), style, "Scryfall")
        {
            Dpi = width is { } w ? (int)Math.Round(w / (CardFormat.Standard.WidthMm / ArtGeometry.MmPerInch)) : null,
        };
    }

    /// <summary>What is special about a printing's frame, or null for the usual one.</summary>
    private static string? FrameName(JsonElement card)
    {
        var effects = card.TryGetProperty("frame_effects", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()).ToHashSet() : [];
        string?[] names =
        [
            effects.Contains("showcase") ? "Showcase" : null,
            effects.Contains("extendedart") ? "Extended art" : null,
            effects.Contains("etched") ? "Etched" : null,
            ScryfallJson.Text(card, "border_color") switch { "borderless" => "Borderless", "white" => "White border", _ => null },
            IsTrue("textless") ? "Textless" : IsTrue("full_art") ? "Full art" : null,
            ScryfallJson.Text(card, "frame") switch { "1993" => "1993 frame", "1997" => "Retro frame", "2003" => "2003 frame", "future" => "Future frame", _ => null },
        ];
        return names.Any(n => n is not null) ? string.Join(", ", names.Where(n => n is not null)) : null;

        bool IsTrue(string name) => card.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }

    /// <summary>Scryfall's ID for the printing some art came from, or null.</summary>
    internal static Guid? PrintingOf(ArtRef art) =>
        art.Kind == ArtKind.Scryfall && ReadKey(art.Key) is { } addresses &&
        Guid.TryParse(Path.GetFileNameWithoutExtension(addresses.Full.AbsolutePath), out var id) ? id : null;

    // The key holds both addresses. It can come from someone else's project file, so it is checked every time.
    private static (Uri Preview, Uri Full)? ReadKey(string key) =>
        key.Split(' ') is [var preview, var full] && ImageAddress(preview) is { } p && ImageAddress(full) is { } f ? (p, f) : null;

    internal static Uri? ImageAddress(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps &&
        address.IsDefaultPort && address.UserInfo.Length == 0 && address.Host == ImageHost ? address : null;

    public void Dispose() => images.Dispose();
}

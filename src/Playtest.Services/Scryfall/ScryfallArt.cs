using System.Text.Json;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Services.Scryfall;

/// <summary>Offers every printing of a card. Images are used whole, artist and copyright line included.</summary>
public sealed class ScryfallArt(ScryfallApi api, ScryfallPictures pictures, IImageLibrary library) : IArtFinder
{
    public const string ImageHost = "cards.scryfall.io";

    private const int MaxPages = 20; // of 175 printings, far more than any card has

    // Best first. Widths are only given where Scryfall documents them.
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
        var next = $"cards/search?q={Uri.EscapeDataString($"!\"{name}\"")}&unique=prints";
        for (var i = 0; i < MaxPages && next is not null; i++)
        {
            if (await api.GetAsync(next, a => ReadPage(a, cardName), cancel) is not { } page) break;
            found.AddRange(page.Found);
            next = page.Next;
        }

        // Scryfall also finds cards with this name on their second half only, such as "Emeritus of Truce // Swords to Plowshares".
        // Those only count if there is nothing else.
        return [.. found.Where(p => p.IsNamed || !found.Exists(q => q.IsNamed)).Select(p => p.Option)];
    }

    private sealed record Page(IReadOnlyList<(ArtOption, bool)> Found, string? Next);

    private static Page ReadPage(JsonElement answer, string cardName) => new(
        [.. answer.GetProperty("data").EnumerateArray().Select(card => (Option: ReadPrinting(card, cardName)!, IsNamed(card, cardName))).Where(p => p.Option is not null)],
        answer.TryGetProperty("has_more", out var more) && more.ValueKind == JsonValueKind.True &&
            Uri.TryCreate(ScryfallJson.Text(answer, "next_page"), UriKind.Absolute, out var next) ? next.AbsoluteUri : null);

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
        var key = await pictures.GetAsync(pick(addresses), cancel);
        return addresses.Preview == addresses.Full ? art with { PreviewKey = key, LibraryKey = key } : with(art, key); // some have only one size
    }

    private static ArtOption? ReadPrinting(JsonElement card, string askedFor)
    {
        if (ScryfallJson.Text(card, "image_status") is "missing" or "placeholder")
            return null;

        if (ScryfallJson.Images(card, ScryfallJson.FaceNamed(card, askedFor)) is not { } sizes)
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
            Details = string.Join(" · ", new[]
            {
                (ScryfallJson.Text(ScryfallJson.FaceNamed(card, askedFor), "artist") ?? ScryfallJson.Text(card, "artist")) is { Length: > 0 } artist ? $"Art by {artist}" : null,
                ScryfallJson.Text(card, "released_at") is { Length: >= 4 } released ? released[..4] : null,
            }.OfType<string>()),
            Dpi = width is { } w ? (int)Math.Round(w / (CardFormat.Standard.WidthMm / ArtGeometry.MmPerInch)) : null,
        };
    }

    /// <summary>Null for the usual frame.</summary>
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

    internal static Guid? PrintingOf(ArtRef art) =>
        art.Kind == ArtKind.Scryfall && ReadKey(art.Key) is { } addresses &&
        Guid.TryParse(Path.GetFileNameWithoutExtension(addresses.Full.AbsolutePath), out var id) ? id : null;

    // Can come from someone else's project file, so it is checked every time.
    private static (Uri Preview, Uri Full)? ReadKey(string key) =>
        key.Split(' ') is [var preview, var full] && ImageAddress(preview) is { } p && ImageAddress(full) is { } f ? (p, f) : null;

    /// <summary>Scryfall drops its older art addresses after 1 January 2027. The newer ones differ only in this.</summary>
    internal static Uri? ArtAddress(string? text) =>
        ImageAddress(text?.Contains("/art_crop/") == true ? text.Replace("/art_crop/", "/art/").Replace(".jpg", ".webp") : text);

    internal static Uri? ImageAddress(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps &&
        address.IsDefaultPort && address.UserInfo.Length == 0 && address.Host == ImageHost ? address : null;
}

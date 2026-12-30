using System.Globalization;
using System.Text.RegularExpressions;
using Playtest.Core.Creator;
using Playtest.Core.Projects;

namespace Playtest.Services.Scryfall;

/// <param name="Address">Scryfall's, or a picture of the person's own in the library.</param>
internal sealed record Artwork(string Address, string Artist, string SetSymbol)
{
    private const string Own = "own:";

    public static Artwork Of(string picture, string setSymbol) => new(Own + picture, "", setSymbol);

    /// <summary>Its library key, or null if this is Scryfall's art.</summary>
    public string? OwnPicture => Address.StartsWith(Own, StringComparison.Ordinal) ? Address[Own.Length..] : null;
}

/// <param name="Crop">Where the person moved the art in this frame, or null.</param>
internal sealed partial record FrameKey(string Style, Artwork Art, string CardName, ArtCrop? Crop = null)
{
    private const char Between = '|';

    public override string ToString() => string.Join(Between, Style, Art.Address, Art.Artist.Replace(Between, ' '), CardName.Replace(Between, ' '), Art.SetSymbol) +
        (Crop is null ? "" : string.Create(CultureInfo.InvariantCulture, $"{Between}{Crop.Zoom:0.####},{Crop.X:0.####},{Crop.Y:0.####}"));

    /// <summary>Null if the art isn't a frame. The key can come from someone else's project file, so it is checked every time.</summary>
    public static FrameKey? Read(ArtRef? art)
    {
        if (art is not { Kind: ArtKind.Frame } || art.Key.Split(Between) is not [var style, var address, var artist, var name, .. { Length: <= 2 } rest]) return null;
        var symbol = rest is [var given, ..] && Symbol().IsMatch(given) ? given : ""; // older projects have no symbol
        var saved = new Artwork(address, artist, symbol);
        if (saved.OwnPicture is null)
        {
            if (ScryfallArt.ArtAddress(address) is not { } checkedAddress) return null;
            saved = saved with { Address = checkedAddress.AbsoluteUri };
        }
        return new FrameKey(style, saved, name, rest is [_, var crop] ? ReadCrop(crop) : null);
    }

    private static ArtCrop? ReadCrop(string saved)
    {
        double[] numbers = [.. saved.Split(',').Select(n => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN)];
        return numbers is [var zoom, var x, var y] && numbers.All(double.IsFinite) ? new ArtCrop(zoom, x, y) { FillsGaps = true } : null;
    }

    [GeneratedRegex(@"\A[a-z0-9]{2,16}-[curms]\z")]
    private static partial Regex Symbol();
}

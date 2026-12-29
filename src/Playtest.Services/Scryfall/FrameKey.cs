using System.Text.RegularExpressions;
using Playtest.Core.Projects;

namespace Playtest.Services.Scryfall;

/// <summary>The art inside a frame, and what is printed with it.</summary>
/// <param name="Address">Scryfall's address for it, or a picture of the person's own in the library.</param>
internal sealed record Artwork(string Address, string Artist, string SetSymbol)
{
    private const string Own = "own:";

    public static Artwork Of(string picture, string setSymbol) => new(Own + picture, "", setSymbol);

    /// <summary>The library key of the person's own picture, or null if this is Scryfall's art.</summary>
    public string? OwnPicture => Address.StartsWith(Own, StringComparison.Ordinal) ? Address[Own.Length..] : null;
}

/// <summary>What the key of a frame holds.</summary>
internal sealed partial record FrameKey(string Style, Artwork Art, string CardName)
{
    private const char Between = '|';

    public override string ToString() => string.Join(Between, Style, Art.Address, Art.Artist.Replace(Between, ' '), CardName.Replace(Between, ' '), Art.SetSymbol);

    /// <summary>Returns null if the art isn't a frame. The key can come from someone else's project file, so it is checked every time.</summary>
    public static FrameKey? Read(ArtRef? art)
    {
        if (art is not { Kind: ArtKind.Frame } || art.Key.Split(Between) is not [var style, var address, var artist, var name, .. { Length: <= 1 } rest]) return null;
        var symbol = rest is [var given] && Symbol().IsMatch(given) ? given : ""; // frames chosen before there were symbols have none
        var saved = new Artwork(address, artist, symbol);
        if (saved.OwnPicture is null)
        {
            if (ScryfallArt.ArtAddress(address) is not { } checkedAddress) return null;
            saved = saved with { Address = checkedAddress.AbsoluteUri };
        }
        return new FrameKey(style, saved, name);
    }

    [GeneratedRegex(@"\A[a-z0-9]{2,16}-[curms]\z")]
    private static partial Regex Symbol();
}

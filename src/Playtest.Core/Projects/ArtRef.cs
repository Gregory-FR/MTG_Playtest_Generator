using System.Text.Json.Serialization;

namespace Playtest.Core.Projects;

public enum ArtKind { BuiltIn, Upload, Drive, Scryfall, Custom, Frame }

/// <summary>Which art a card uses.</summary>
/// <param name="Key">Identifies the art within its kind, such as a Drive file ID.</param>
/// <param name="Label">What the person sees, such as the style or artist.</param>
/// <param name="LibraryKey">The checked full-size copy in the image library, once pulled.</param>
/// <param name="PreviewKey">A checked small copy in the image library, good enough for the screen but not for print.</param>
public sealed record ArtRef(ArtKind Kind, string Key, string Label, string? LibraryKey = null, string? PreviewKey = null)
{
    /// <summary>True when this art can be printed as it is.</summary>
    public bool IsReadyToPrint => Kind == ArtKind.BuiltIn || LibraryKey is not null;

    /// <summary>The same for the same art, whether or not its images have been fetched.</summary>
    [JsonIgnore] public (ArtKind Kind, string Key) Id => (Kind, Key);

    public bool IsSameArt(ArtRef? other) => Id == other?.Id;

    /// <summary>The library's best copy: full size, or else the preview.</summary>
    [JsonIgnore] public string? BestKey => LibraryKey ?? PreviewKey;

    [JsonIgnore] public IEnumerable<string> Images => new[] { LibraryKey, PreviewKey }.OfType<string>();

    /// <summary>True when the app can get this art's images again by itself, so deleting them loses nothing.</summary>
    public bool CanBeFetchedAgain => Kind is ArtKind.Scryfall or ArtKind.Drive or ArtKind.Frame;

    public ArtRef WithoutImages(IReadOnlySet<string> keys)
    {
        var (full, small) = (LibraryKey is not null && keys.Contains(LibraryKey), PreviewKey is not null && keys.Contains(PreviewKey));
        return full || small ? this with { LibraryKey = full ? null : LibraryKey, PreviewKey = small ? null : PreviewKey } : this;
    }

    /// <summary>Our own plain card back.</summary>
    public static ArtRef PlainBack { get; } = new(ArtKind.BuiltIn, "plain-back", "Plain back");
}

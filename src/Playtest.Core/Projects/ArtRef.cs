using System.Text.Json.Serialization;

namespace Playtest.Core.Projects;

public enum ArtKind { BuiltIn, Upload, Drive, Scryfall, Custom, Frame }

/// <param name="Key">Unique within its kind, such as a Drive file ID.</param>
/// <param name="Label">Shown to the person, such as a style or artist.</param>
/// <param name="LibraryKey">The full-size copy in the image library, once pulled.</param>
/// <param name="PreviewKey">A small copy in the image library, good enough for the screen but not for print.</param>
public sealed record ArtRef(ArtKind Kind, string Key, string Label, string? LibraryKey = null, string? PreviewKey = null)
{
    public bool IsReadyToPrint => Kind == ArtKind.BuiltIn || LibraryKey is not null;

    /// <summary>The same whether or not its images have been fetched.</summary>
    [JsonIgnore] public (ArtKind Kind, string Key) Id => (Kind, Key);

    public bool IsSameArt(ArtRef? other) => Id == other?.Id;

    [JsonIgnore] public string? BestKey => LibraryKey ?? PreviewKey;

    [JsonIgnore] public IEnumerable<string> Images => new[] { LibraryKey, PreviewKey }.OfType<string>();

    /// <summary>The app can get the images again by itself, so deleting them loses nothing.</summary>
    public bool CanBeFetchedAgain => Kind is ArtKind.Scryfall or ArtKind.Drive or ArtKind.Frame;

    public ArtRef WithoutImages(IReadOnlySet<string> keys)
    {
        var (full, small) = (LibraryKey is not null && keys.Contains(LibraryKey), PreviewKey is not null && keys.Contains(PreviewKey));
        return full || small ? this with { LibraryKey = full ? null : LibraryKey, PreviewKey = small ? null : PreviewKey } : this;
    }

    public static ArtRef PlainBack { get; } = new(ArtKind.BuiltIn, "plain-back", "Plain back");
}

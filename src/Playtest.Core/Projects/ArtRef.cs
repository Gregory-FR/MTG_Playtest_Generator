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

    /// <summary>True for the same art, whether or not its images have been fetched.</summary>
    public bool IsSameArt(ArtRef? other) => other is not null && Kind == other.Kind && Key == other.Key;

    /// <summary>Our own plain card back. The official one is never supplied.</summary>
    public static ArtRef PlainBack { get; } = new(ArtKind.BuiltIn, "plain-back", "Plain back");
}

using Playtest.Core.Cards;
using Playtest.Core.Layout;

namespace Playtest.Core.Creator;

public sealed record FrameStyleInfo(string Id, string Name)
{
    /// <summary>Made from pictures, not drawn by the app.</summary>
    public bool IsReal { get; init; }

    /// <summary>From a single set.</summary>
    public bool IsShowcase { get; init; }

    public bool IsFullArt { get; init; }

    /// <summary>Not offered, but cards saved with it are still drawn.</summary>
    public bool IsRetired { get; init; }

    /// <summary>One of <see cref="FrameStyleIds"/>, if it only suits that kind of card.</summary>
    public string? OnlyFor { get; init; }
}

public enum CardPart { Art, Title, RealName, ManaCost, TypeLine, Text, Stats, Artist }

/// <summary>In millimetres from the card's cut corner.</summary>
public sealed record CardRegion(CardPart Part, RectMm Area);

/// <summary>The message is shown to the person.</summary>
public sealed record CardWarning(CardPart Part, string Message);

/// <summary>The area the art fills, and the whole picture behind it.</summary>
public sealed record PlacedArt(RectMm Area, RectMm Picture)
{
    /// <summary>The picture without what is cut off.</summary>
    public RectMm Kept { get; init; } = Picture;
}

public sealed record DrawnCard(byte[] Png, IReadOnlyList<CardRegion> Regions, IReadOnlyList<CardWarning> Warnings)
{
    public PlacedArt? Art { get; init; }

    /// <summary>The frame and the text on layers of their own, if asked for. The PNG then only has what lies below them.</summary>
    public byte[]? Frame { get; init; }
    public byte[]? Words { get; init; }

    /// <summary>The parts of the art between those two, or null if none were brought in front of the frame.</summary>
    public byte[]? InFront { get; init; }

    /// <summary>The parts of the frame that art shows through unless they are made solid. Only filled in along with the layers.</summary>
    public FramePart SeeThrough { get; init; }

    /// <summary>Gaps beside the art were only filled roughly, so it is worth drawing again.</summary>
    public bool IsRough { get; init; }

    public RectMm? AreaOf(CardPart part) => Regions.FirstOrDefault(r => r.Part == part)?.Area;
}

public interface ICustomCardRenderer
{
    const double PrintDpi = 800;

    /// <summary>In the order to offer them.</summary>
    IReadOnlyList<FrameStyleInfo> Styles { get; }

    /// <summary>False for a real frame never printed for such a card, or not in its colours.</summary>
    bool Suits(CustomFace face, string style);

    /// <summary>A small PNG, or null if there is no such symbol.</summary>
    Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default);

    /// <summary>A small PNG of each symbol used in text, by its code, such as W/U.</summary>
    Task<IReadOnlyDictionary<string, byte[]>> DrawTextSymbolsAsync(IReadOnlyCollection<string> codes, CancellationToken cancel = default);

    /// <summary>The same card for the screen, with the frame and the text on layers of their own.</summary>
    /// <param name="isArtOnly">Leaves those two out, for when only the art has moved.</param>
    Task<DrawnCard> DrawLayersAsync(CustomFace face, double dpi, bool isArtOnly = false, bool isQuick = false, CancellationToken cancel = default);

    /// <summary>A small JPEG of the whole art, or null if it is no longer in the library.</summary>
    Task<byte[]?> DrawArtAsync(string artKey, CancellationToken cancel = default);

    /// <summary>A PNG with <see cref="ArtGeometry.MpcBleedMm"/> of bleed on all sides.</summary>
    /// <param name="isQuick">Gaps beside the art are only roughly filled.</param>
    Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default, bool isQuick = false);
}

public static class RealStyles
{
    /// <summary>The usual one first.</summary>
    public static IEnumerable<FrameStyleInfo> RealStylesFor(this ICustomCardRenderer renderer, CustomFace face)
    {
        // Only planeswalkers, sagas and tokens have frames of their own.
        var kind = FrameStyleIds.For(face) is var id and not FrameStyleIds.Land and not FrameStyleIds.Standard ? id : null;
        return renderer.Styles.Where(s => s is { IsReal: true, IsRetired: false } && s.OnlyFor == kind && renderer.Suits(face, s.Id));
    }
}

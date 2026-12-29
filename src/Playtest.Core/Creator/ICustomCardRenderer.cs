using Playtest.Core.Cards;
using Playtest.Core.Layout;

namespace Playtest.Core.Creator;

public sealed record FrameStyleInfo(string Id, string Name)
{
    /// <summary>Made from pictures of real frames, not drawn by the app.</summary>
    public bool IsReal { get; init; }

    /// <summary>A special frame from a single set.</summary>
    public bool IsShowcase { get; init; }

    /// <summary>The art covers the whole card.</summary>
    public bool IsFullArt { get; init; }

    /// <summary>No longer offered, but cards saved with it are still drawn.</summary>
    public bool IsRetired { get; init; }

    /// <summary>One of <see cref="FrameStyleIds"/>, for a frame that only suits that kind of card.</summary>
    public string? OnlyFor { get; init; }
}

/// <summary>A part of a card that can be edited where it is drawn.</summary>
public enum CardPart { Art, Title, RealName, ManaCost, TypeLine, Text, Stats, Artist }

/// <summary>Where a part was drawn, in millimetres from the card's cut corner.</summary>
public sealed record CardRegion(CardPart Part, RectMm Area);

/// <summary>Something worth fixing before printing. The message is written for the person using the app.</summary>
public sealed record CardWarning(CardPart Part, string Message);

/// <summary>Where the art went: the area it fills and the whole picture behind that area.</summary>
public sealed record PlacedArt(RectMm Area, RectMm Picture)
{
    /// <summary>The picture's plain background was carried on above it, so there is no gap there.</summary>
    public bool IsCarriedUp { get; init; }
}

public sealed record DrawnCard(byte[] Png, IReadOnlyList<CardRegion> Regions, IReadOnlyList<CardWarning> Warnings)
{
    /// <summary>Null when there is no art.</summary>
    public PlacedArt? Art { get; init; }

    public RectMm? AreaOf(CardPart part) => Regions.FirstOrDefault(r => r.Part == part)?.Area;
}

/// <summary>Draws cards made in the app. The preview and the finished picture come from the same code.</summary>
public interface ICustomCardRenderer
{
    /// <summary>Sharpness of the finished picture.</summary>
    const double PrintDpi = 800;

    /// <summary>Every frame style, in the order to offer them.</summary>
    IReadOnlyList<FrameStyleInfo> Styles { get; }

    /// <summary>False for a real frame that was never printed for a card like this, such as one without its colour.</summary>
    bool Suits(CustomFace face, string style);

    /// <summary>How sharp a picture of this size, in pixels, prints in the face's frame.</summary>
    int ArtDpi(CustomFace face, int width, int height);

    /// <summary>A small PNG of a set symbol such as khm-m, or null if there is no such symbol.</summary>
    Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default);

    /// <summary>A PNG with <see cref="ArtGeometry.MpcBleedMm"/> of bleed on all sides, and what was drawn where.</summary>
    Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default);
}

public static class RealStyles
{
    /// <summary>The real frames made for this kind of card and its colours, the usual one first.</summary>
    public static IEnumerable<FrameStyleInfo> RealStylesFor(this ICustomCardRenderer renderer, CustomFace face)
    {
        // Planeswalkers, sagas and tokens have frames of their own. A land uses the same ones as everything else.
        var kind = FrameStyleIds.For(face) is var id and not FrameStyleIds.Land and not FrameStyleIds.Standard ? id : null;
        return renderer.Styles.Where(s => s is { IsReal: true, IsRetired: false } && s.OnlyFor == kind && renderer.Suits(face, s.Id));
    }

    public static FrameStyleInfo? FullArtStyle(this ICustomCardRenderer renderer, CustomFace face) => renderer.RealStylesFor(face).FirstOrDefault(s => s.IsFullArt);

    /// <exception cref="OutsideServiceException">There is none for this card.</exception>
    public static FrameStyleInfo NeededFullArtStyle(this ICustomCardRenderer renderer, CustomFace face) =>
        renderer.FullArtStyle(face) ?? throw new OutsideServiceException("There's no full-art frame for this kind of card.");
}

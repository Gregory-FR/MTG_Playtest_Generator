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
    /// <summary>The picture's plain background was carried on above it, so there is no gap.</summary>
    public bool IsCarriedUp { get; init; }
}

public sealed record DrawnCard(byte[] Png, IReadOnlyList<CardRegion> Regions, IReadOnlyList<CardWarning> Warnings)
{
    public PlacedArt? Art { get; init; }

    public RectMm? AreaOf(CardPart part) => Regions.FirstOrDefault(r => r.Part == part)?.Area;
}

public interface ICustomCardRenderer
{
    const double PrintDpi = 800;

    /// <summary>In the order to offer them.</summary>
    IReadOnlyList<FrameStyleInfo> Styles { get; }

    /// <summary>False for a real frame never printed for such a card, or not in its colours.</summary>
    bool Suits(CustomFace face, string style);

    /// <summary>How sharp a picture this many pixels in size prints in the face's frame.</summary>
    int ArtDpi(CustomFace face, int width, int height);

    /// <summary>A small PNG, or null if there is no such symbol.</summary>
    Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default);

    /// <summary>A PNG with <see cref="ArtGeometry.MpcBleedMm"/> of bleed on all sides.</summary>
    /// <param name="isQuick">Gaps beside moved art are only roughly filled.</param>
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

    public static FrameStyleInfo? FullArtStyle(this ICustomCardRenderer renderer, CustomFace face) => renderer.RealStylesFor(face).FirstOrDefault(s => s.IsFullArt);

    /// <exception cref="OutsideServiceException">There is none for this card.</exception>
    public static FrameStyleInfo NeededFullArtStyle(this ICustomCardRenderer renderer, CustomFace face) =>
        renderer.FullArtStyle(face) ?? throw new OutsideServiceException("There's no full-art frame for this kind of card.");
}

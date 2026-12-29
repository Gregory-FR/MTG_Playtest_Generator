using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>
/// One look for a card. A style says where things go and draws the frame; the text, symbols
/// and art are drawn the same way for all of them. Register another to add it to the app.
/// </summary>
public interface IFrameStyle
{
    FrameStyleInfo Info { get; }

    FrameLayout Layout(CustomFace face, FramePalette colours);

    /// <summary>True when the frame was printed for cards like this one, in these colours.</summary>
    bool Suits(CustomFace face) => true;

    /// <summary>The files from the frame pack that this face needs before it can be drawn.</summary>
    IReadOnlyList<string> Parts(CustomFace face) => [];

    /// <summary>Draws everything behind the art, out to the edge of the bleed.</summary>
    void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours);

    /// <summary>Draws the boxes the text goes in, over the art.</summary>
    void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours);
}

public enum BadgeKind { None, Loyalty, Chapter }

/// <summary>Where the parts of a card go, in millimetres from its cut corner.</summary>
public sealed record FrameLayout
{
    /// <summary>Boxes as drawn. Text is kept a little way inside them.</summary>
    public required RectMm Title { get; init; }
    public required RectMm RealName { get; init; }
    public required RectMm Type { get; init; }
    public required RectMm Text { get; init; }
    public required RectMm Stats { get; init; }
    public required RectMm SmallPrint { get; init; }
    public required RectMm Art { get; init; }

    /// <summary>Art carries on down to here, in millimetres, behind boxes that are see-through.</summary>
    public double? ArtRunsTo { get; init; }

    /// <summary>The small print has nothing but art behind it, so it needs a dark edge to be read.</summary>
    public bool HasPrintOnArt { get; init; }

    /// <summary>How much of each corner of the art is cut off.</summary>
    public double ArtCorner { get; init; }

    public required SKColor BoxInk { get; init; }
    public required SKColor SmallPrintInk { get; init; }

    /// <summary>For the name and type line, when they aren't on the same colour as the text.</summary>
    public SKColor? TitleInk { get; init; }

    /// <summary>For the type line, when it differs from the name.</summary>
    public SKColor? TypeInk { get; init; }

    /// <summary>The box in the bottom corner. Left out, it follows the ink.</summary>
    public (SKColor Fill, SKColor Edge, SKColor Ink)? StatsBox { get; init; }
    public bool CentreTitle { get; init; }

    /// <summary>Toughness goes under power, not beside it.</summary>
    public bool HasStackedStats { get; init; }
    public BadgeKind Badges { get; init; }
    public double MaxTextSize { get; init; } = 3.1;

    /// <summary>Where the middle of each cost symbol goes, first to last, for a frame that doesn't have them in the title bar.</summary>
    internal IReadOnlyList<(double X, double Y)>? CostSpots { get; init; }

    /// <summary>Fonts, sizes and symbols.</summary>
    internal Lettering Letters { get; init; } = Lettering.Own;

    /// <summary>Set by frames made from pictures, which bring their own boxes and badges.</summary>
    internal Real.RealDetails? Real { get; init; }

    /// <summary>With art behind the text, a short text gets a smaller box so more of the art shows.</summary>
    public double? ShrinkTextTo { get; init; }

    /// <summary>True when there is a text box to draw.</summary>
    public bool HasText { get; init; } = true;

    /// <summary>A large mana symbol for basic lands.</summary>
    public (string Code, RectMm Area)? Emblem { get; init; }

    /// <summary>The same layout with a text box this high. The type line stays on top of it.</summary>
    public FrameLayout WithTextHeight(double height)
    {
        var drop = Text.Height - Math.Clamp(height, ShrinkTextTo ?? Text.Height, Text.Height);
        return this with
        {
            Text = Text with { Y = Text.Y + drop, Height = Text.Height - drop },
            Type = Type with { Y = Type.Y + drop },
        };
    }
}

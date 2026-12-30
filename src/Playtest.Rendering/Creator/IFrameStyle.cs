using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

// Says where things go and draws the frame. Text, symbols and art are drawn the same way for every style.
internal interface IFrameStyle
{
    FrameStyleInfo Info { get; }

    FrameLayout Layout(CustomFace face, FramePalette colours);

    // The frame was printed for cards like this one, in these colours.
    bool Suits(CustomFace face) => true;

    // Files from the frame pack that must be fetched before drawing.
    IReadOnlyList<string> Parts(CustomFace face) => [];

    // Out to the edge of the bleed.
    void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours);

    void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours);
}

internal enum BadgeKind { None, Loyalty, Chapter }

// In millimetres from the card's cut corner.
internal sealed record FrameLayout
{
    // Boxes as drawn. Text is kept a little way inside them.
    public required RectMm Title { get; init; }
    public required RectMm RealName { get; init; }

    // The frame has a real place for the card's own name, so none is drawn for it.
    public bool HasNameStrip { get; init; }
    public required RectMm Type { get; init; }
    public required RectMm Text { get; init; }
    public required RectMm Stats { get; init; }
    public required RectMm SmallPrint { get; init; }
    public required RectMm Art { get; init; }

    // Art carries on down to here, behind see-through boxes.
    public double? ArtRunsTo { get; init; }

    // Only art is behind the small print, so it needs a dark edge to be read.
    public bool HasPrintOnArt { get; init; }

    // Cut off each corner of the art.
    public double ArtCorner { get; init; }

    public required SKColor BoxInk { get; init; }
    public required SKColor SmallPrintInk { get; init; }

    // For the name and type line, when not the text's colour.
    public SKColor? TitleInk { get; init; }

    // For the type line, when not the name's colour.
    public SKColor? TypeInk { get; init; }

    // The corner box. If null, it follows the ink.
    public (SKColor Fill, SKColor Edge, SKColor Ink)? StatsBox { get; init; }
    public bool CentreTitle { get; init; }

    // Toughness goes under power, not beside it.
    public bool HasStackedStats { get; init; }
    public BadgeKind Badges { get; init; }
    public double MaxTextSize { get; init; } = 3.1;

    // The middle of each cost symbol, first to last, for a frame without them in the title bar.
    internal IReadOnlyList<(double X, double Y)>? CostSpots { get; init; }

    internal Lettering Letters { get; init; } = Lettering.Own;

    // For frames made from pictures, which bring their own boxes and badges.
    internal Real.RealDetails? Real { get; init; }

    // With art behind it, a short text gets a smaller box so more of the art shows.
    public double? ShrinkTextTo { get; init; }

    public bool HasText { get; init; } = true;

    // For basic lands.
    public (string Code, RectMm Area)? Emblem { get; init; }

    // The type line stays on top of the box.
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

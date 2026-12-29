using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>Tall art behind the text, with a row for each loyalty ability.</summary>
internal sealed class PlaneswalkerFrame : FacetFrame
{
    public override FrameStyleInfo Info { get; } = new(FrameStyleIds.Planeswalker, "Planeswalker");

    public override FrameLayout Layout(CustomFace face, FramePalette colours) => Base(colours) with
    {
        Art = new(Side + .4, 9.9, BoxWidth - .8, 68.7),
        ArtCorner = 1.3,
        Type = new(Side, 42.8, BoxWidth, 5.4),
        Text = new(Side, 48.2, BoxWidth, 30.8),
        Badges = BadgeKind.Loyalty,
        ShrinkTextTo = 16,
        MaxTextSize = 2.9,
    };

    public override void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        Box(canvas, layout.Title, colours);
        DrawTypeAndText(canvas, layout, colours, 226);
    }
}

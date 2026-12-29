using Playtest.Core.Creator;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>Tall art down the left, with the story's chapters beside it.</summary>
internal sealed class SagaFrame : FacetFrame
{
    public override FrameStyleInfo Info { get; } = new(FrameStyleIds.Saga, "Saga");

    public override FrameLayout Layout(CustomFace face, FramePalette colours) => Base(colours) with
    {
        Type = new(Side, 10.2, BoxWidth, 5.4),
        RealName = new(Side + 3, 15.6, 0, 3.3),
        Art = new(Side + .4, 16.4, 21.6, 62.2),
        ArtCorner = 1.3,
        Text = new(26, 16, 33.8, 63),
        Badges = BadgeKind.Chapter,
        MaxTextSize = 2.9,
    };

    public override void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        Box(canvas, layout.Title, colours);
        Box(canvas, layout.Type, colours);
        Box(canvas, layout.Text, colours);
    }
}

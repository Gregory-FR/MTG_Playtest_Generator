using Playtest.Core.Creator;

namespace Playtest.Rendering.Creator.Frames;

internal sealed class StandardFrame : FacetFrame
{
    public override FrameStyleInfo Info { get; } = new(FrameStyleIds.Standard, "Standard");

    public override FrameLayout Layout(CustomFace face, FramePalette colours) => Base(colours);
}

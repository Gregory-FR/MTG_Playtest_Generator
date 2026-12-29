using Playtest.Core.Creator;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>One large gem-shaped picture with a centred name. The text box is only as tall as its text.</summary>
internal sealed class TokenFrame : FacetFrame
{
    public override FrameStyleInfo Info { get; } = new(FrameStyleIds.Token, "Token");

    public override FrameLayout Layout(CustomFace face, FramePalette colours) => Base(colours) with
    {
        Title = new(Side + 5, 3.2, BoxWidth - 10, 6.4),
        Art = new(Side + .4, 6.4, BoxWidth - .8, 72.2),
        ArtCorner = 7,
        CentreTitle = true,
        ShrinkTextTo = IsBlank(face) ? 0 : 7.5,
        HasText = !IsBlank(face),
    };
}

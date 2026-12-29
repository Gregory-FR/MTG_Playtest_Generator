using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>A frame described by where things go and two short drawing steps. <see cref="AlternateFrames"/> lists them.
/// Real frames have taken their place, so they are only drawn for cards that already use them.</summary>
internal sealed class ThemedFrame(string id, string name, Func<FramePalette, FrameLayout> plan, Action<Brush> behindArt, Action<Brush> overArt) : IFrameStyle
{
    public FrameStyleInfo Info { get; } = new(id, name) { IsRetired = true };

    public FrameLayout Layout(CustomFace face, FramePalette colours)
    {
        var layout = plan(colours);
        var isBlank = string.IsNullOrWhiteSpace(face.RulesText) && string.IsNullOrWhiteSpace(face.FlavorText);
        var badges = FrameStyleIds.For(face.TypeLine) switch
        {
            FrameStyleIds.Planeswalker => BadgeKind.Loyalty,
            FrameStyleIds.Saga => BadgeKind.Chapter,
            _ => BadgeKind.None,
        };
        // Planeswalkers and stories have a lot to say, so the art gives up some room.
        if (badges != BadgeKind.None && layout.HasText)
        {
            const double more = 8;
            layout = layout with
            {
                Badges = badges,
                MaxTextSize = 2.9,
                Type = layout.Type with { Y = layout.Type.Y - more },
                Text = layout.Text with { Y = layout.Text.Y - more, Height = layout.Text.Height + more },
                Art = layout.Art.Bottom <= layout.Type.Y + 1 ? layout.Art with { Height = layout.Art.Height - more } : layout.Art,
            };
        }
        // Over full art, no text means no empty box.
        return isBlank && layout.ShrinkTextTo is not null ? layout with { ShrinkTextTo = 0, HasText = false } : layout;
    }

    public void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours) => behindArt(new Brush(canvas, layout, colours));

    public void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours) => overArt(new Brush(canvas, layout, colours));
}

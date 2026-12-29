using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>Art over the whole card, with dark see-through boxes.</summary>
internal sealed class BorderlessFrame : FacetFrame
{
    private static readonly SKColor Night = new(0x12, 0x13, 0x18);
    private static readonly SKColor LightInk = new(0xFA, 0xFA, 0xF8);

    public override FrameStyleInfo Info { get; } = new(FrameStyleIds.Borderless, "Borderless");

    public override FrameLayout Layout(CustomFace face, FramePalette colours) => Base(colours) with
    {
        Art = WholeCard,
        BoxInk = LightInk,
        SmallPrintInk = LightInk,
        ShrinkTextTo = IsBlank(face) ? 0 : 8,
        HasText = !IsBlank(face),
    };

    public override void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours) => DrawGround(canvas, colours);

    public override void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        // Darken the bottom so the small print can be read over any art.
        using (var shade = new SKPaint())
        {
            using var fade = SKShader.CreateLinearGradient(new(0, 68), new(0, 84), [Night.WithAlpha(0), Night.WithAlpha(215)], SKShaderTileMode.Clamp);
            shade.Shader = fade;
            canvas.DrawRect(new RectMm(WholeCard.X, 68, WholeCard.Width, WholeCard.Bottom - 68).ToSkia(), shade);
        }
        DarkBox(canvas, layout.Title, colours, 200);
        if (layout.HasText)
            DarkBox(canvas, layout.Text, colours, 200, top: 0);
        DarkBox(canvas, layout.Type, colours, 225, bottom: layout.HasText ? 0 : Corner);
    }

    private static void DarkBox(SKCanvas canvas, RectMm area, FramePalette colours, byte strength, double top = Corner, double bottom = Corner)
    {
        using var shape = Pen.Facet(area, top, top, bottom, bottom);
        Pen.Shape(canvas, shape, Night.WithAlpha(strength));
        using var line = Pen.Line(colours.Ground, .35);
        using var across = SKShader.CreateLinearGradient(new(24, 0), new(39, 0),
            [Pen.Mix(colours.Ground, SKColors.White, .25), Pen.Mix(colours.Second?.Ground ?? colours.Ground, SKColors.White, .25)], SKShaderTileMode.Clamp);
        line.Shader = across;
        canvas.DrawPath(shape, line);
    }
}

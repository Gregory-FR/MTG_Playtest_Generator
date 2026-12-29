using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>What our own frames share: a cut-gem look made of flat angled shapes and boxes with cut corners.</summary>
internal abstract class FacetFrame : IFrameStyle
{
    protected static readonly SKColor DarkInk = new(0x1C, 0x1A, 0x1E);
    protected static readonly RectMm WholeCard = new RectMm(0, 0, CardFormat.Standard.WidthMm, CardFormat.Standard.HeightMm).Inflate(ArtGeometry.MpcBleedMm);

    protected const double Side = 3.2, BoxWidth = 63 - 2 * Side;

    public abstract FrameStyleInfo Info { get; }

    public abstract FrameLayout Layout(CustomFace face, FramePalette colours);

    public virtual void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        DrawGround(canvas, colours);
        using var edge = Pen.Facet(layout.Art.Inflate(.35), layout.ArtCorner);
        Pen.Shape(canvas, edge, colours.Deep);
    }

    public virtual void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        Box(canvas, layout.Title, colours);
        DrawTypeAndText(canvas, layout, colours);
    }

    protected static FrameLayout Base(FramePalette colours) => new()
    {
        Title = new(Side, 3.2, BoxWidth, 6.4),
        RealName = new(Side + 3, 9.6, 0, 3.3),
        Art = new(Side + .4, 9.9, BoxWidth - .8, 36.5),
        ArtCorner = 0,
        Type = new(Side, 46.4, BoxWidth, 5.4),
        Text = new(Side, 51.8, BoxWidth, 27.2),
        Stats = new(47.4, 79.4, 12.4, 5.3),
        SmallPrint = new(Side + .4, 80, 42, 4.8),
        BoxInk = DarkInk,
        SmallPrintInk = colours.GroundInk,
    };

    protected static bool IsBlank(CustomFace face) =>
        string.IsNullOrWhiteSpace(face.RulesText) && string.IsNullOrWhiteSpace(face.FlavorText);

    protected static void DrawGround(SKCanvas canvas, FramePalette colours)
    {
        var all = WholeCard.ToSkia();
        using (var ground = new SKPaint())
        {
            var right = colours.Second?.Ground ?? colours.Ground;
            using var across = SKShader.CreateLinearGradient(
                new(24, 0), new(39, 0), [colours.Ground, right], SKShaderTileMode.Clamp);
            ground.Shader = across;
            canvas.DrawRect(all, ground);
        }

        // Large flat facets, lighter towards the top left as if lit from there.
        Facet(SKColors.White, 26, (all.Left, all.Top), (40, all.Top), (all.Left, 30));
        Facet(SKColors.White, 16, (all.Left, all.Top), (all.Right, all.Top), (20, 50), (all.Left, 62));
        Facet(SKColors.Black, 22, (all.Right, 26), (all.Right, all.Bottom), (30, all.Bottom));
        Facet(SKColors.Black, 34, (all.Right, 62), (all.Right, all.Bottom), (all.Left, all.Bottom), (all.Left, 82), (34, 76));
        Facet(SKColors.White, 12, (all.Left, 40), (12, 58), (all.Left, 80));

        void Facet(SKColor colour, byte strength, params ReadOnlySpan<(double, double)> points)
        {
            using var shape = Pen.Polygon(points);
            Pen.Shape(canvas, shape, colour.WithAlpha(strength));
        }
    }

    /// <summary>The type line sits on the text box like a lid. With no text it is a box of its own.</summary>
    protected static void DrawTypeAndText(SKCanvas canvas, FrameLayout layout, FramePalette colours, byte strength = 255)
    {
        var tinted = colours with { Panel = colours.Lid };
        if (!layout.HasText)
        {
            Box(canvas, layout.Type, tinted);
            return;
        }
        Box(canvas, layout.Text, colours, strength, top: 0);
        Box(canvas, layout.Type, tinted, bottom: 0);
    }

    protected const double Corner = 1.3;

    protected static void Box(SKCanvas canvas, RectMm area, FramePalette colours, byte strength = 255, double top = Corner, double bottom = Corner)
    {
        using var shape = Pen.Facet(area, top, top, bottom, bottom);
        Pen.Shape(canvas, shape, colours.Panel.WithAlpha(strength), colours.Deep, .35);
    }
}

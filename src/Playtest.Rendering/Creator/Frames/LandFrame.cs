using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Frames;

/// <summary>A wide view: art from edge to edge above a band of ground. Basic lands get a large mana symbol.</summary>
internal sealed class LandFrame : FacetFrame
{
    private static readonly Dictionary<string, string> BasicTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Plains"] = "W", ["Island"] = "U", ["Swamp"] = "B", ["Mountain"] = "R", ["Forest"] = "G", ["Wastes"] = "C",
    };

    public override FrameStyleInfo Info { get; } = new(FrameStyleIds.Land, "Land");

    public override FrameLayout Layout(CustomFace face, FramePalette colours)
    {
        var isBlank = IsBlank(face);
        var layout = Base(colours) with
        {
            Art = new RectMm(WholeCard.X, WholeCard.Y, WholeCard.Width, 72 - WholeCard.Y),
            Type = new(Side, 51.2, BoxWidth, 5.4),
            Text = new(Side, 56.6, BoxWidth, 22.4),
            ShrinkTextTo = isBlank ? 6.5 : 8,
            HasText = !isBlank,
        };
        if (!isBlank || Mana(face) is not { } mana)
            return layout;
        return layout with { ShrinkTextTo = 9.5, Emblem = (mana, new RectMm(31.5 - 5.5, 78 - 5.5, 11, 11)), SmallPrint = layout.SmallPrint with { Width = 21 } };
    }

    public override void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours) => DrawGround(canvas, colours);

    public override void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        // The ground rises to a shallow peak instead of a straight edge.
        using var ridge = Pen.Polygon((WholeCard.X, 66), (31.5, 62), (WholeCard.Right, 66), (WholeCard.Right, WholeCard.Bottom), (WholeCard.X, WholeCard.Bottom));
        canvas.Save();
        canvas.ClipPath(ridge, SKClipOperation.Intersect, true);
        DrawGround(canvas, colours);
        canvas.Restore();
        using (var edge = Pen.Line(colours.Deep, .5))
        {
            canvas.DrawLine((float)WholeCard.X, 66, 31.5f, 62, edge);
            canvas.DrawLine(31.5f, 62, (float)WholeCard.Right, 66, edge);
        }
        base.DrawOverArt(canvas, layout, colours);
    }

    private static string? Mana(CustomFace face)
    {
        var words = face.TypeLine.Split(' ').Append(face.Name.Trim());
        var made = words.Select(w => BasicTypes.GetValueOrDefault(w)).OfType<string>().Distinct().ToArray();
        return made is [var one] ? one : null;
    }
}

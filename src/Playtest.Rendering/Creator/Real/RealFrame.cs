using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>A real frame: which pictures it is made of and where the parts of a card go on it.</summary>
/// <param name="Frame">The picture for a colour: w, u, b, r, g, m (gold), a (artifact), v (vehicle), c (colourless), l (land), or l and a colour or m.</param>
internal sealed record RealPlan(string Id, string Name, Func<string, string> Frame, FrameLayout Layout)
{
    public string? OnlyFor { get; init; }

    /// <summary>Marks the thin coloured lines, the text box and the outer frame, so each can come from another colour's picture.</summary>
    public string? Pinline { get; init; }
    public string? Rules { get; init; }
    public string? Outer { get; init; }

    public Func<string, string>? Corner { get; init; }

    /// <summary>Where the whole corner picture goes, with its shadow.</summary>
    public RectMm CornerArea { get; init; }
    public Func<string, string>? Crown { get; init; }

    /// <summary>With art right to the sides, a crown has no legs reaching down over it.</summary>
    public bool HasCrownLegs { get; init; } = true;

    /// <summary>For small print straight on the frame: true for the colours it has to be white on.</summary>
    public Func<string, bool> HasDarkSides { get; init; } = _ => false;

    /// <summary>Extra pictures, such as loyalty badges.</summary>
    public IReadOnlyList<string> Extras { get; init; } = [];
    public Action<RowDrawing>? DrawRow { get; init; }

    /// <summary>A background for each row, kept to the shape of this mask.</summary>
    public Action<RowDrawing>? DrawBand { get; init; }
    public string? RowsMask { get; init; }

    /// <summary>A thin line above flavour text, as on cards since 2015.</summary>
    public bool HasFlavorLine { get; init; }
}

/// <summary>One row of the text box, for a frame that draws its own badges.</summary>
internal sealed record RowDrawing(SKCanvas Canvas, FrameParts Parts, FrameLayout Layout, int Index, bool IsLast, TextRow Row, RectMm Area);

/// <summary>What the writing needs from a picture frame.</summary>
internal sealed record RealDetails(RealPlan Plan, FrameParts Parts, RealLook Look)
{
    public void DrawCorner(SKCanvas canvas)
    {
        if (RealFrame.CornerFor(Plan, Parts, Look) is { } corner)
            canvas.DrawImage(Parts.Picture(corner), Plan.CornerArea.ToSkia(), CustomCardRenderer.Shrinking);
    }

    public void DrawRows(SKCanvas canvas, FrameLayout layout, TextBlock text)
    {
        if (Plan.RowsMask is { } mask && Plan.DrawBand is { } drawBand)
        {
            canvas.SaveLayer();
            for (var i = 0; i < text.Rows.Count; i++)
                drawBand(Row(i));
            using (var keep = new SKPaint { BlendMode = SKBlendMode.DstIn })
                canvas.DrawImage(Parts.Picture(mask), new SKRect(0, 0, (float)CardFormat.Standard.WidthMm, (float)CardFormat.Standard.HeightMm), CustomCardRenderer.Shrinking, keep);
            canvas.Restore();
        }
        for (var i = 0; i < text.Rows.Count; i++)
        {
            var (row, area) = text.Rows[i];
            Plan.DrawRow?.Invoke(Row(i));
            if (!row.IsFlavor || i == 0 || !Plan.HasFlavorLine) continue;
            using var line = Pen.Line(layout.BoxInk.WithAlpha(90), .12);
            var y = (float)(area.Y - layout.Letters.RowGap / 2);
            canvas.DrawLine((float)area.X, y, (float)area.Right, y, line);
        }

        RowDrawing Row(int i) => new(canvas, Parts, layout, i, i == text.Rows.Count - 1, text.Rows[i].Row, text.Rows[i].Area);
    }
}

/// <summary>Builds a card from the real frame pictures.</summary>
internal sealed class RealFrame(RealPlan plan, FrameParts parts) : IFrameStyle
{
    private static readonly RectMm CrownArea = new(1.38, 1.657, 60.24, 15.42);

    private sealed record Layer(string Picture, string? Mask = null, bool IsRightHalf = false);

    public RealPlan Plan => plan;
    public FrameStyleInfo Info { get; } = new(plan.Id, plan.Name) { IsReal = true, OnlyFor = plan.OnlyFor };

    public IReadOnlyList<string> Parts(CustomFace face)
    {
        var look = RealLook.For(face);
        var symbols = ManaText.Cost(face.ManaCost).Concat(RealLook.Symbols(face.RulesText)).Concat(RealLook.Symbols(face.FlavorText)).Select(parts.Symbols.FileFor);
        return [.. Layers(look).SelectMany(l => new[] { l.Picture, l.Mask })
            .Append(CornerFor(plan, parts, look)).Append(CrownFor(look))
            .Append(plan.RowsMask).Concat(plan.Extras).Concat(FrameParts.FontNames).Concat(symbols).OfType<string>().Distinct()];
    }

    public FrameLayout Layout(CustomFace face, FramePalette colours)
    {
        var look = RealLook.For(face);
        return plan.Layout with
        {
            Letters = plan.Layout.Letters with { Symbols = parts.Symbols },
            Real = new RealDetails(plan, parts, look),
            SmallPrintInk = plan.HasDarkSides(Single(look, isPart: true)) ? SKColors.White : plan.Layout.SmallPrintInk,
        };
    }

    public void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours) => canvas.Clear(SKColors.Black);

    public void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        var look = layout.Real!.Look;
        foreach (var layer in Layers(look))
            Draw(canvas, layer);
        if (CrownFor(look) is not { } crown) return;
        using (var black = Pen.Fill(SKColors.Black))
            canvas.DrawRect(new RectMm(-Bleed, -Bleed, Card.WidthMm + 2 * Bleed, Bleed + 4.2).ToSkia(), black);
        DrawTitleBar(canvas, look);
        canvas.Save();
        if (!plan.HasCrownLegs)
            canvas.ClipRect(new RectMm(0, 0, Card.WidthMm, 10.1).ToSkia());
        canvas.DrawImage(parts.Picture(crown), CrownArea.ToSkia(), CustomCardRenderer.Shrinking);
        canvas.Restore();
    }

    internal static string? CornerFor(RealPlan plan, FrameParts parts, RealLook look) =>
        plan.Corner is { } corner ? FirstThere(parts, corner, look.IsVehicle && look.Colours.Length == 0 ? "v" : Single(look, isPart: true)) : null;

    private string? CrownFor(RealLook look) => plan.Crown is { } crown && look.IsLegendary ? FirstThere(parts, crown, Single(look, isPart: true)) : null;

    /// <summary>The one letter that sums up a card.</summary>
    private static string Single(RealLook look, bool isPart = false) => look switch
    {
        { IsLand: true } => isPart ? "l" : look.Colours.Length switch { 0 => "l", 1 => "l" + look.Colours, _ => "lm" },
        { Colours.Length: > 1 } => "m",
        { Colours.Length: 1 } => look.Colours,
        { IsVehicle: true } => "v",
        _ => "a",
    };

    private IEnumerable<Layer> Layers(RealLook look)
    {
        if (look.Colours.Length == 2 && plan.Pinline is not null)
        {
            // Gold, or plain for a land, with each colour's half of the thin lines and text box.
            yield return new(Picture(look.IsLand ? "l" : "m"));
            foreach (var mask in new[] { plan.Pinline, plan.Rules }.OfType<string>())
            {
                yield return new(Picture(Half(0)), mask);
                yield return new(Picture(Half(1)), mask, IsRightHalf: true);
            }
        }
        else
        {
            yield return new(Picture(Single(look)));
        }
        if (look is { IsArtifact: true, IsLand: false, Colours.Length: > 0 } && plan.Outer is not null)
            yield return new(Picture(look.IsVehicle ? "v" : "a"), plan.Outer);

        string Half(int i) => (look.IsLand ? "l" : "") + look.Colours[i];
    }

    private string Picture(string letter) => FirstThere(parts, plan.Frame, letter) ?? throw new InvalidOperationException($"The {plan.Id} frame has no picture for {letter}.");

    /// <summary>Not every frame was printed in every colour, so the nearest one stands in.</summary>
    private static string? FirstThere(FrameParts parts, Func<string, string> file, string letter)
    {
        string[] tries = letter switch
        {
            "v" => ["v", "a"],
            "l" => ["l", "a", "c"],
            "lm" => ["lm", "l", "a"],
            ['l', var colour] => [letter, "l", $"{colour}"],
            _ => [letter, "m", "a"],
        };
        return tries.Select(file).FirstOrDefault(parts.Has);
    }

    private const double Bleed = ArtGeometry.MpcBleedMm;
    private static CardFormat Card => CardFormat.Standard;

    private void DrawTitleBar(SKCanvas canvas, RealLook look)
    {
        // The bar itself starts above the crown's lower edge, so it goes back over the black.
        canvas.Save();
        canvas.ClipRect(new RectMm(3.4, 4.05, 56.2, 1).ToSkia());
        foreach (var layer in Layers(look))
            Draw(canvas, layer);
        canvas.Restore();
    }

    private void Draw(SKCanvas canvas, Layer layer)
    {
        var all = new RectMm(-Bleed, -Bleed, Card.WidthMm + 2 * Bleed, Card.HeightMm + 2 * Bleed).ToSkia();
        if (layer.Mask is null)
        {
            Fill(canvas, all, layer.Picture, SKBlendMode.SrcOver);
            return;
        }
        canvas.SaveLayer();
        Fill(canvas, all, layer.Picture, SKBlendMode.SrcOver);
        Fill(canvas, all, layer.Mask, SKBlendMode.DstIn);
        if (layer.IsRightHalf)
        {
            // Real two-colour cards blend in the middle rather than meeting at a line.
            using var blend = SKShader.CreateLinearGradient(new((float)(Card.WidthMm * .4), 0), new((float)(Card.WidthMm * .6), 0), [SKColors.Transparent, SKColors.Black], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = blend, BlendMode = SKBlendMode.DstIn };
            canvas.DrawRect(all, paint);
        }
        canvas.Restore();
    }

    /// <summary>Draws a card-sized picture, with its edge carried on into the bleed.</summary>
    private void Fill(SKCanvas canvas, SKRect area, string name, SKBlendMode blend)
    {
        var picture = parts.Picture(name);
        var size = SKMatrix.CreateScale((float)Card.WidthMm / picture.Width, (float)Card.HeightMm / picture.Height);
        using var shader = picture.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, CustomCardRenderer.Shrinking, size);
        using var paint = new SKPaint { Shader = shader, BlendMode = blend };
        canvas.DrawRect(area, paint);
    }
}

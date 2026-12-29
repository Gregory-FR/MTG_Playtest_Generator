using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>How a frame shows two colours, copied from printed two-colour cards.</summary>
internal enum TwoColours
{
    /// <summary>All gold, apart from what the frame's own masks pick out.</summary>
    Gold,

    /// <summary>One colour on the left and the other on the right.</summary>
    Halves,

    /// <summary>Halves, with gold behind the name and the type line.</summary>
    HalvesWithGoldBars,

    /// <summary>Gold, with the text box in halves.</summary>
    GoldWithHalvedText,
}

/// <summary>A real frame: which pictures it is made of and where the parts of a card go on it.</summary>
/// <param name="Frame">The picture for a colour: w, u, b, r, g, m (gold), a (artifact), v (vehicle), c (colourless), l (land), or l and a colour or m.</param>
internal sealed record RealPlan(string Id, string Name, Func<string, string> Frame, FrameLayout Layout)
{
    public string? OnlyFor { get; init; }
    public bool IsShowcase { get; init; }
    public bool IsFullArt { get; init; }

    /// <summary>Marks the thin coloured lines, the text box and the outer frame, so each can come from another colour's picture.</summary>
    public string? Pinline { get; init; }
    public string? Rules { get; init; }
    public string? Outer { get; init; }

    public TwoColours TwoColours { get; init; }

    /// <summary>For a frame with a place made for the set symbol. Otherwise it ends the type line.</summary>
    public RectMm? SymbolSpot { get; init; }

    /// <summary>A different picture for legendary cards.</summary>
    public Func<string, string>? LegendFrame { get; init; }

    /// <summary>The picture carried on past the cut edge, for frames that reach it. It is a little bigger than a card.</summary>
    public Func<string, string>? Margin { get; init; }

    /// <summary>For a frame printed on only some cards.</summary>
    public Func<CustomFace, bool> IsFor { get; init; } = _ => true;

    /// <summary>See-through boxes that need something pale behind them, or dark art would hide the text.</summary>
    public bool HasPaleBoxes { get; init; }

    /// <summary>The colours dark enough for white writing on their bars and corner box.</summary>
    public string WhiteTitlesOn { get; init; } = "";

    public Func<string, string>? Corner { get; init; }

    /// <summary>Where the whole corner picture goes, with its shadow.</summary>
    public RectMm CornerArea { get; init; }
    public Func<string, string>? Crown { get; init; }
    public RectMm CrownArea { get; init; } = new(1.38, 1.657, 60.24, 15.42);

    /// <summary>A crown that stands clear of the frame needs the black border put back behind it.</summary>
    public bool HasBlackBehindCrown { get; init; }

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
/// <param name="SetSymbol">The symbol at the end of the type line.</param>
internal sealed record RealDetails(RealPlan Plan, FrameParts Parts, RealLook Look, SetSymbols.SetSymbol? SetSymbol)
{
    /// <summary>What the type line has to leave free for the symbol.</summary>
    public double SetSymbolRoom => SetSymbol is null || Plan.SymbolSpot is not null ? 0 : SetSymbol.WidthOnCard + 1;

    public void DrawSetSymbol(SKCanvas canvas, FrameLayout layout)
    {
        SetSymbol?.Draw(canvas, Plan.SymbolSpot ?? layout.Type with { Width = layout.Type.Width - .8 }, isCentred: Plan.SymbolSpot is not null);
    }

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
    /// <param name="Areas">Only these parts of the picture, as boxes with rounded ends.</param>
    private sealed record Layer(string Picture, string? Mask = null, bool IsRightHalf = false, RectMm[]? Areas = null);

    public RealPlan Plan => plan;
    public FrameStyleInfo Info { get; } = new(plan.Id, plan.Name) { IsReal = true, OnlyFor = plan.OnlyFor, IsShowcase = plan.IsShowcase, IsFullArt = plan.IsFullArt };

    public IReadOnlyList<string> Parts(CustomFace face)
    {
        var look = RealLook.For(face);
        var symbols = ManaText.Cost(face.ManaCost).Concat(ManaText.SymbolsIn(face.RulesText)).Concat(ManaText.SymbolsIn(face.FlavorText)).Select(parts.Symbols.FileFor);
        return [.. Layers(look).SelectMany(l => new[] { l.Picture, l.Mask })
            .Append(CornerFor(plan, parts, look)).Concat(Crowns(look)).Append(MarginFor(look))
            .Append(plan.RowsMask).Append(parts.Sets.FileFor(face.SetSymbol)).Concat(plan.Extras).Concat(FrameParts.FontNames).Concat(symbols).OfType<string>().Distinct()];
    }

    public FrameLayout Layout(CustomFace face, FramePalette colours)
    {
        var look = RealLook.For(face);
        var isWhite = plan.WhiteTitlesOn.Contains(Single(look, isPart: true), StringComparison.Ordinal);
        return plan.Layout with
        {
            Letters = plan.Layout.Letters with { Symbols = parts.Symbols },
            Real = new RealDetails(plan, parts, look, parts.Sets.Open(face.SetSymbol)),
            TitleInk = isWhite ? SKColors.White : plan.Layout.TitleInk,
            StatsBox = isWhite ? (SKColors.White, SKColors.White, SKColors.White) : plan.Layout.StatsBox,
            SmallPrintInk = plan.HasDarkSides(Single(look, isPart: true)) ? SKColors.White : plan.Layout.SmallPrintInk,
        };
    }

    public void DrawBehindArt(SKCanvas canvas, FrameLayout layout, FramePalette colours) => canvas.Clear(SKColors.Black);

    public void DrawOverArt(SKCanvas canvas, FrameLayout layout, FramePalette colours)
    {
        var look = layout.Real!.Look;
        if (plan.HasPaleBoxes)
        {
            using var pale = Pen.Fill(SKColors.White.WithAlpha(190));
            foreach (var box in new[] { layout.Title, layout.Type, layout.Text })
                canvas.DrawRoundRect(box.ToSkia(), 1.6f, 1.6f, pale);
        }
        DrawLayers(canvas, look);
        if (MarginFor(look) is { } margin)
            DrawMargin(canvas, margin);
        if (Crowns(look) is not { Count: > 0 } crowns) return;
        if (plan.HasBlackBehindCrown)
        {
            using (var black = Pen.Fill(SKColors.Black))
                canvas.DrawRect(new RectMm(-Bleed, -Bleed, Card.WidthMm + 2 * Bleed, Bleed + 4.2).ToSkia(), black);
            DrawTitleBar(canvas, look);
        }
        canvas.Save();
        if (!plan.HasCrownLegs)
            canvas.ClipRect(new RectMm(0, 0, Card.WidthMm, 10.1).ToSkia());
        canvas.DrawImage(parts.Picture(crowns[0]), plan.CrownArea.ToSkia(), CustomCardRenderer.Shrinking);
        if (crowns.Count > 1)
        {
            var area = plan.CrownArea.ToSkia();
            canvas.SaveLayer();
            canvas.DrawImage(parts.Picture(crowns[1]), area, CustomCardRenderer.Shrinking);
            KeepRightHalf(canvas, area);
            canvas.Restore();
        }
        canvas.Restore();
    }

    public bool Suits(CustomFace face)
    {
        var look = RealLook.For(face);
        string[] wanted = Single(look) switch
        {
            "v" or "a" => ["v", "a", "c"],
            ['l', ..] => ["l"],
            var letter => [letter],
        };
        return plan.IsFor(face) && wanted.Any(w => parts.Has(plan.Frame(w)));
    }

    internal static string? CornerFor(RealPlan plan, FrameParts parts, RealLook look) =>
        plan.Corner is { } corner ? FirstThere(parts, corner, look.IsVehicle && look.Colours.Length == 0 ? "v" : Single(look, isPart: true)) : null;

    /// <summary>The crown of a legendary card, or its left and right halves.</summary>
    private IReadOnlyList<string> Crowns(RealLook look)
    {
        if (plan.Crown is not { } crown || !look.IsLegendary) return [];
        var letters = IsHalved(look) && !look.IsLand ? look.Colours.Select(c => $"{c}") : [Single(look, isPart: true)];
        return [.. letters.Select(l => FirstThere(parts, crown, l)).OfType<string>()];
    }

    private string? MarginFor(RealLook look) => plan.Margin is { } margin ? FirstThere(parts, margin, Single(look)) : null;

    private bool IsHalved(RealLook look) => look.Colours.Length == 2 && plan.TwoColours != TwoColours.Gold;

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
        var layout = plan.Layout;
        var gold = Picture(look.IsLand ? "l" : "m");
        if (IsHalved(look) && plan.TwoColours == TwoColours.GoldWithHalvedText)
        {
            yield return new(gold);
            yield return new(Picture(Half(0)), Areas: [layout.Text]);
            yield return new(Picture(Half(1)), IsRightHalf: true, Areas: [layout.Text]);
        }
        else if (IsHalved(look))
        {
            yield return new(Picture(Half(0)));
            yield return new(Picture(Half(1)), IsRightHalf: true);
            if (plan.TwoColours == TwoColours.HalvesWithGoldBars)
                yield return new(gold, Areas: [layout.Title, layout.Type]);
        }
        else if (look.Colours.Length == 2 && plan.Pinline is not null)
        {
            // Gold, or plain for a land, with each colour's half of the thin lines and text box.
            yield return new(gold);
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
        string Picture(string letter) => FirstThere(parts, look.IsLegendary && plan.LegendFrame is { } legend ? legend : plan.Frame, letter)
            ?? throw new InvalidOperationException($"The {plan.Id} frame has no picture for {letter}.");
    }

    /// <summary>Not every frame was printed in every colour, so the nearest one stands in.</summary>
    private static string? FirstThere(FrameParts parts, Func<string, string> file, string letter)
    {
        string[] tries = letter switch
        {
            "v" => ["v", "a", "c", "m", "w"],
            "a" => ["a", "c", "m", "w"],
            "l" => ["l", "a", "c", "m", "w"],
            "lm" => ["lm", "l", "a", "m", "w"],
            ['l', var colour] => [letter, "l", $"{colour}", "m", "w"],
            _ => [letter, "m", "a", "w"],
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
        DrawLayers(canvas, look);
        canvas.Restore();
    }

    /// <summary>Puts the whole frame together before it goes over the art, which shows through parts of it.</summary>
    private void DrawLayers(SKCanvas canvas, RealLook look)
    {
        canvas.SaveLayer();
        foreach (var layer in Layers(look))
            Draw(canvas, layer);
        canvas.Restore();
    }

    private void Draw(SKCanvas canvas, Layer layer)
    {
        var all = new RectMm(-Bleed, -Bleed, Card.WidthMm + 2 * Bleed, Card.HeightMm + 2 * Bleed).ToSkia();
        canvas.Save();
        if (layer.Areas is { } areas)
        {
            using var shape = new SKPathBuilder();
            foreach (var a in areas)
                shape.AddRoundRect(new SKRoundRect(a.ToSkia(), 1.6f));
            using var path = shape.Detach();
            canvas.ClipPath(path, SKClipOperation.Intersect, antialias: true);
        }
        if (layer.IsRightHalf && layer.Mask is null)
        {
            // Takes the place of what is under it, bit by bit, also where the frame is see-through.
            using (var fade = RightHalf(SKBlendMode.DstOut))
                canvas.DrawRect(all, fade);
            using var add = new SKPaint { BlendMode = SKBlendMode.Plus };
            canvas.SaveLayer(add);
        }
        else if (layer.Mask is not null)
        {
            canvas.SaveLayer();
        }
        else
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Save();
        }
        Fill(canvas, all, layer.Picture, SKBlendMode.SrcOver);
        if (layer.Mask is not null)
            Fill(canvas, all, layer.Mask, SKBlendMode.DstIn);
        if (layer.IsRightHalf)
            KeepRightHalf(canvas, all);
        canvas.Restore();
        canvas.Restore();
    }

    private static void KeepRightHalf(SKCanvas canvas, SKRect area)
    {
        using var paint = RightHalf(SKBlendMode.DstIn);
        canvas.DrawRect(area, paint);
    }

    /// <summary>Real two-colour cards blend in the middle rather than meeting at a line.</summary>
    private static SKPaint RightHalf(SKBlendMode blend)
    {
        using var across = SKShader.CreateLinearGradient(new((float)(Card.WidthMm * .4), 0), new((float)(Card.WidthMm * .6), 0), [SKColors.Transparent, SKColors.Black], SKShaderTileMode.Clamp);
        return new SKPaint { Shader = across, BlendMode = blend };
    }

    private void DrawMargin(SKCanvas canvas, string name)
    {
        const double perMm = 1500 / 63.0, perMmLarge = 2010 / 63.0;
        var picture = parts.Picture(name);
        var scale = picture.Width > 2000 ? perMmLarge : perMm;
        var (width, height) = (picture.Width / scale, picture.Height / scale);
        canvas.Save();
        canvas.ClipRect(new RectMm(0, 0, Card.WidthMm, Card.HeightMm).ToSkia(), SKClipOperation.Difference);
        canvas.DrawImage(picture, new RectMm((Card.WidthMm - width) / 2, (Card.HeightMm - height) / 2, width, height).ToSkia(), CustomCardRenderer.Shrinking);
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

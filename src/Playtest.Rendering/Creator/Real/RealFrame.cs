using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

// Copied from printed two-colour cards.
internal enum TwoColours
{
    // Apart from what the frame's own masks pick out.
    Gold,

    Halves,

    // Gold behind the name and the type line.
    HalvesWithGoldBars,

    GoldWithHalvedText,
}

/// <param name="Frame">The picture for a colour: w, u, b, r, g, m (gold), a (artifact), v (vehicle), c (colourless), l (land), or l and a colour or m.</param>
internal sealed record RealPlan(string Id, string Name, Func<string, string> Frame, FrameLayout Layout)
{
    public string? OnlyFor { get; init; }
    public bool IsShowcase { get; init; }
    public bool IsFullArt { get; init; }

    // Masks for the thin coloured lines, the text box and the outer frame, so each can come from another colour's picture.
    public string? Pinline { get; init; }
    public string? Rules { get; init; }
    public string? Outer { get; init; }

    public TwoColours TwoColours { get; init; }

    // If null, the symbol ends the type line.
    public RectMm? SymbolSpot { get; init; }

    public Func<string, string>? LegendFrame { get; init; }

    // Carries on past the cut edge, so it is a little bigger than a card.
    public Func<string, string>? Margin { get; init; }

    public Func<CustomFace, bool> IsFor { get; init; } = _ => true;

    // See-through boxes need something pale behind them, or dark art would hide the text.
    public bool HasPaleBoxes { get; init; }

    // Letters of the colours dark enough for white writing on their bars and corner box.
    public string WhiteTitlesOn { get; init; } = "";

    public Func<string, string>? Corner { get; init; }

    // The whole corner picture, with its shadow.
    public RectMm CornerArea { get; init; }
    public Func<string, string>? Crown { get; init; }
    public RectMm CrownArea { get; init; } = new(1.38, 1.657, 60.24, 15.42);

    // The strip under the title for the card's own name, when it has a nickname. As on Ikoria's Godzilla cards.
    public NameStrip? NameStrip { get; init; }

    // Takes the place of the crown when the strip is there.
    public Func<string, string>? NameCrown { get; init; }

    // A crown clear of the frame needs the black border put back behind it.
    public bool HasBlackBehindCrown { get; init; }

    // With art right to the sides, a crown has no legs over it.
    public bool HasCrownLegs { get; init; } = true;

    // True for the colours on which small print straight on the frame has to be white.
    public Func<string, bool> HasDarkSides { get; init; } = _ => false;

    // Such as loyalty badges.
    public IReadOnlyList<string> Extras { get; init; } = [];
    public Action<RowDrawing>? DrawRow { get; init; }

    // A background for each row, kept to the shape of RowsMask.
    public Action<RowDrawing>? DrawBand { get; init; }
    public string? RowsMask { get; init; }

    // As on cards since 2015.
    public bool HasFlavorLine { get; init; }
}

/// <param name="Picture">A whole title bar with the strip below it.</param>
/// <param name="Area">Where that whole picture goes.</param>
/// <param name="Strip">The only part of it to draw.</param>
/// <param name="Name">Where the name is written.</param>
internal sealed record NameStrip(Func<string, string> Picture, RectMm Area, RectMm Strip, RectMm Name)
{
    public NameStrip Lower(double by) => this with { Area = Down(Area, by), Strip = Down(Strip, by), Name = Down(Name, by) };

    private static RectMm Down(RectMm area, double by) => area with { Y = area.Y + by };
}

// For a frame that draws its own badges.
internal sealed record RowDrawing(SKCanvas Canvas, FrameParts Parts, FrameLayout Layout, int Index, bool IsLast, TextRow Row, RectMm Area);

internal sealed record RealDetails(RealPlan Plan, FrameParts Parts, RealLook Look, SetSymbols.SetSymbol? SetSymbol)
{
    public bool HasNameStrip { get; init; }

    // What the type line has to leave free.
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

internal sealed class RealFrame(RealPlan plan, FrameParts parts) : IFrameStyle
{
    // Areas: only these parts of the picture, as boxes with rounded ends.
    private sealed record Layer(string Picture, string? Mask = null, bool IsRightHalf = false, RectMm[]? Areas = null);

    public RealPlan Plan => plan;
    public FrameStyleInfo Info { get; } = new(plan.Id, plan.Name) { IsReal = true, OnlyFor = plan.OnlyFor, IsShowcase = plan.IsShowcase, IsFullArt = plan.IsFullArt };

    public IReadOnlyList<string> Parts(CustomFace face)
    {
        var look = RealLook.For(face);
        var symbols = ManaText.Cost(face.ManaCost).Concat(ManaText.SymbolsIn(face.RulesText)).Concat(ManaText.SymbolsIn(face.FlavorText)).Select(parts.Symbols.FileFor);
        return [.. Layers(look).SelectMany(l => new[] { l.Picture, l.Mask })
            .Append(CornerFor(plan, parts, look)).Concat(Crowns(look, HasStrip(face))).Concat(HasStrip(face) ? StripPictures(look) : []).Append(MarginFor(look))
            .Append(plan.RowsMask).Append(parts.Sets.FileFor(face.SetSymbol)).Concat(plan.Extras).Concat(FrameParts.FontNames).Concat(symbols).OfType<string>().Distinct()];
    }

    public FrameLayout Layout(CustomFace face, FramePalette colours)
    {
        var look = RealLook.For(face);
        var isWhite = plan.WhiteTitlesOn.Contains(Single(look, isPart: true), StringComparison.Ordinal);
        var layout = plan.Layout;
        if (HasStrip(face))
        {
            var (strip, text) = (plan.NameStrip!, layout.Text);
            var top = Math.Max(text.Y, strip.Strip.Bottom);
            layout = layout with { HasNameStrip = true, RealName = strip.Name, Text = text with { Y = top, Height = text.Bottom - top } };
        }
        return layout with
        {
            Letters = plan.Layout.Letters with { Symbols = parts.Symbols },
            Real = new RealDetails(plan, parts, look, parts.Sets.Open(face.SetSymbol)) { HasNameStrip = HasStrip(face) },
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
        DrawCrown(canvas, look, layout.Real.HasNameStrip);
        if (layout.Real.HasNameStrip)
            DrawNameStrip(canvas, plan.NameStrip!, look);
    }

    private bool HasStrip(CustomFace face) => face.HasNickname && plan.NameStrip is not null;

    private void DrawNameStrip(SKCanvas canvas, NameStrip strip, RealLook look)
    {
        if (UsesNameCrown(look)) return; // it has the strip already
        canvas.Save();
        canvas.ClipRect(strip.Strip.ToSkia());
        DrawHalves(canvas, StripPictures(look), strip.Area.ToSkia());
        canvas.Restore();
    }

    private bool UsesNameCrown(RealLook look) => look.IsLegendary && plan.NameCrown is not null;

    private void DrawCrown(SKCanvas canvas, RealLook look, bool hasStrip)
    {
        if (Crowns(look, hasStrip) is not { Count: > 0 } crowns) return;
        if (plan.HasBlackBehindCrown)
        {
            using (var black = Pen.Fill(SKColors.Black))
                canvas.DrawRect((Card.WithBleed(Bleed) with { Height = Bleed + 4.2 }).ToSkia(), black);
            DrawTitleBar(canvas, look);
        }
        canvas.Save();
        if (hasStrip && UsesNameCrown(look))
        {
            // Its title bar is see-through and dark, so the frame's own is kept.
            using var bar = new SKRoundRect(NameCrownBar.ToSkia(), 1.5f, 2.6f);
            canvas.ClipRoundRect(bar, SKClipOperation.Difference, antialias: true);
            DrawHalves(canvas, crowns, NameCrownArea.ToSkia());
        }
        else
        {
            if (!plan.HasCrownLegs)
                canvas.ClipRect(new RectMm(0, 0, Card.WidthMm, 10.1).ToSkia());
            DrawHalves(canvas, crowns, plan.CrownArea.ToSkia());
        }
        canvas.Restore();
    }

    private static readonly RectMm NameCrownArea = new(1.51, 1.51, 59.98, 11.32), NameCrownBar = new(3.85, 4.28, 55.3, 5);

    // One picture, or the left of one and the right of another.
    private void DrawHalves(SKCanvas canvas, IReadOnlyList<string> pictures, SKRect area)
    {
        canvas.DrawImage(parts.Picture(pictures[0]), area, CustomCardRenderer.Shrinking);
        if (pictures.Count < 2) return;
        canvas.SaveLayer();
        canvas.DrawImage(parts.Picture(pictures[1]), area, CustomCardRenderer.Shrinking);
        KeepRightHalf(canvas, area);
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

    private IReadOnlyList<string> Crowns(RealLook look, bool hasStrip) =>
        look.IsLegendary && (hasStrip ? plan.NameCrown ?? plan.Crown : plan.Crown) is { } crown ? Coloured(crown, look, IsHalved(look) && !look.IsLand) : [];

    // It carries on the thin coloured lines, so it is split where they are.
    private IReadOnlyList<string> StripPictures(RealLook look) =>
        Coloured(plan.NameStrip!.Picture, look, IsHalved(look) || look.Colours.Length == 2 && plan.Pinline is not null);

    private IReadOnlyList<string> Coloured(Func<string, string> picture, RealLook look, bool isHalved)
    {
        var letters = isHalved ? look.Colours.Select(c => $"{c}") : [Single(look, isPart: true)];
        return [.. letters.Select(l => FirstThere(parts, picture, l)).OfType<string>()];
    }

    private string? MarginFor(RealLook look) => plan.Margin is { } margin ? FirstThere(parts, margin, Single(look)) : null;

    private bool IsHalved(RealLook look) => look.Colours.Length == 2 && plan.TwoColours != TwoColours.Gold;

    // The one letter that sums up a card.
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

    // Not every frame was printed in every colour, so the nearest one stands in.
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
        // The bar starts above the crown's lower edge, so it goes back over the black.
        canvas.Save();
        canvas.ClipRect(new RectMm(3.4, 4.05, 56.2, 1).ToSkia());
        DrawLayers(canvas, look);
        canvas.Restore();
    }

    // Put together before it goes over the art, which shows through parts of it.
    private void DrawLayers(SKCanvas canvas, RealLook look)
    {
        canvas.SaveLayer();
        foreach (var layer in Layers(look))
            Draw(canvas, layer);
        canvas.Restore();
    }

    private void Draw(SKCanvas canvas, Layer layer)
    {
        var all = Card.WithBleed(Bleed).ToSkia();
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
            // Replaces what is under it, also where the frame is see-through.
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

    // Real two-colour cards blend in the middle rather than meeting at a line.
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

    // Carries the picture's edge on into the bleed.
    private void Fill(SKCanvas canvas, SKRect area, string name, SKBlendMode blend)
    {
        var picture = parts.Picture(name);
        var size = SKMatrix.CreateScale((float)Card.WidthMm / picture.Width, (float)Card.HeightMm / picture.Height);
        using var shader = picture.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, CustomCardRenderer.Shrinking, size);
        using var paint = new SKPaint { Shader = shader, BlendMode = blend };
        canvas.DrawRect(area, paint);
    }
}

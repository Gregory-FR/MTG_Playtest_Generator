using Playtest.Core.Creator;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <summary>All the writing on a face: worked out first, so boxes can fit it, then drawn over the frame.</summary>
internal sealed class FaceText
{
    public const string SmallPrintLine = "Playtest card, not for sale";

    /// <summary>Below this, in millimetres, print is hard to read across a table. About 6 points.</summary>
    private const double ReadableSize = 2.1;
    private const double SmallestSize = 1.6;

    private double Inset => _layout.Letters.Inset;
    private double CostSize => _layout.Letters.CostSize;

    private readonly CustomFace _face;
    private readonly FrameLayout _layout;
    private readonly TextBlock _block;
    private readonly List<CardRegion> _regions = [];
    private readonly List<CardWarning> _warnings = [];
    private readonly List<Line> _lines = [];
    private readonly RectMm? _realName;
    private readonly double _costWidth;

    private readonly record struct Line(TextRole Role, string Text, double X, double Baseline, double Size, double Squeeze, SKColor? Ink)
    {
        public bool IsShadowed { get; init; }
        public bool IsEdged { get; init; }
    }

    public IReadOnlyList<CardRegion> Regions => _regions;
    public IReadOnlyList<CardWarning> Warnings => _warnings;
    internal TextBlock Block => _block;

    public static FaceText Prepare(CustomFace face, ref FrameLayout layout)
    {
        var l = layout.Letters;
        if (l.HasCurlyQuotes)
            face = face with { Name = TextRows.Curl(face.Name), Nickname = face.Nickname is { } nickname ? TextRows.Curl(nickname) : null, RulesText = TextRows.Curl(face.RulesText), FlavorText = TextRows.Curl(face.FlavorText.Replace("*", "")) };
        var rows = TextRows.For(face, layout.Badges);
        if (layout.ShrinkTextTo is not null)
            layout = layout.WithTextHeight(!layout.HasText ? 0
                : TextBlock.HeightAt(layout.MaxTextSize, rows, layout.Text.Width - 2 * l.Inset, l.BadgeWidth, l.RowGap, l) + 2 * l.TextInset + (layout.Badges == BadgeKind.None ? 0 : 1.5 * rows.Count));
        return new FaceText(face, layout, rows);
    }

    private FaceText(CustomFace face, FrameLayout layout, IReadOnlyList<TextRow> rows)
    {
        (_face, _layout) = (face, layout);

        _regions.Add(new(CardPart.Art, layout.Art));
        _costWidth = PrepareTitle();
        _realName = PrepareRealName();
        AddLine(CardPart.TypeLine, "type line", layout.Letters.Type, face.TypeLine.Trim(), layout.Type with { Width = layout.Type.Width - (layout.Real?.SetSymbolRoom ?? 0) }, layout.Letters.TypeSize, false, layout.TypeInk ?? layout.TitleInk);
        _regions.Add(new(CardPart.TypeLine, layout.Type));

        var box = layout.Text;
        var l = layout.Letters;
        var inside = new RectMm(box.X + Inset, box.Y + l.TextInset, box.Width - 2 * Inset, box.Height - 2 * l.TextInset);
        _block = TextBlock.Fit(rows, inside, layout.MaxTextSize, SmallestSize, l.BadgeWidth, l.RowGap, l);
        if (layout.Real is not null && face.Stats.Length > 0)
        {
            // Real cards keep their text clear of the corner box. Raise it a little at a time until it is.
            for (var less = .4; _block.Touches(layout.Stats) && less <= 6; less += .4)
                _block = TextBlock.Fit(rows, inside with { Height = inside.Height - less }, layout.MaxTextSize, SmallestSize, l.BadgeWidth, l.RowGap, l);
        }
        _regions.Add(new(CardPart.Text, layout.HasText ? layout.Text : new(layout.Type.X, layout.Type.Y - 8, layout.Type.Width, 7)));
        CheckText();

        PrepareStats();
        PrepareSmallPrint();
    }

    public void Draw(SKCanvas canvas, FramePalette colours)
    {
        if (_realName is { } tab && _face.HasNickname)
        {
            using var shape = Pen.Facet(tab, 0, 0, 1, 1);
            Pen.Shape(canvas, shape, colours.Deep);
        }
        DrawRows(canvas, colours);
        DrawStatsBox(canvas, colours);
        foreach (var line in _lines)
        {
            for (var i = 0; line.IsEdged && i < 8; i++)
                Pen.Text(canvas, line.Role, line.Text, line.X + .13 * Math.Cos(i * Math.PI / 4), line.Baseline + .13 * Math.Sin(i * Math.PI / 4), line.Size, SKColors.Black.WithAlpha(170), line.Squeeze, null);
            Pen.Text(canvas, line.Role, line.Text, line.X, line.Baseline, line.Size, line.Ink ?? _layout.BoxInk, line.Squeeze, line.IsShadowed ? _layout.Letters.Shadow : null);
        }
        DrawCost(canvas);
        _layout.Real?.DrawSetSymbol(canvas, _layout);
        if (_layout.Emblem is { } emblem)
        {
            using var ring = Pen.Fill(colours.Deep);
            canvas.DrawCircle((float)emblem.Area.CentreX, (float)emblem.Area.CentreY, (float)emblem.Area.Width / 2, ring);
            var size = emblem.Area.Width - 1;
            ManaSymbols.Draw(canvas, emblem.Code, emblem.Area.CentreX - size / 2, emblem.Area.CentreY, size, _layout.Letters.Symbols);
        }
    }

    private const double CostGap = .25;

    private double PrepareTitle()
    {
        var bar = _layout.Title;
        var codes = ManaText.Cost(_face.ManaCost);
        var width = codes.Sum(c => ManaSymbols.Width(c) * CostSize + CostGap);
        width = Math.Min(width, bar.Width * .6);
        if (_layout.CostSpots is { } spots)
        {
            AddLine(CardPart.Title, "name", _layout.Letters.Title, _face.Title, bar, _layout.Letters.TitleSize, _layout.CentreTitle, _layout.TitleInk);
            _regions.Add(new(CardPart.Title, bar));
            _regions.Add(new(CardPart.ManaCost, new RectMm(spots[0].X - CostSize / 2, spots[0].Y - CostSize / 2, CostSize, spots[^1].Y - spots[0].Y + CostSize)));
            WarnAboutUnknown(codes, CardPart.ManaCost);
            return width;
        }
        AddLine(CardPart.Title, "name", _layout.Letters.Title, _face.Title, bar with { Width = bar.Width - (width > 0 ? width + 1 : 0) }, _layout.Letters.TitleSize, _layout.CentreTitle, _layout.TitleInk);

        // The cost always has somewhere to click, even when there isn't one, but not on top of the name.
        var spare = bar.Right - _lines.Select(l => l.X + Pen.Measure(l.Role, l.Text, l.Size) * l.Squeeze).LastOrDefault(bar.X);
        var clickable = Math.Max(width + 2, Math.Clamp(spare, 4, 9));
        _regions.Add(new(CardPart.Title, bar with { Width = bar.Width - clickable }));
        _regions.Add(new(CardPart.ManaCost, bar with { X = bar.Right - clickable, Width = clickable }));
        WarnAboutUnknown(codes, CardPart.ManaCost);
        return width;
    }

    private RectMm? PrepareRealName()
    {
        if (_face.Nickname is null) return null;
        const double size = 2.2;
        var name = _face.Name.Trim();
        var spot = _layout.RealName;
        var widest = _layout.Title.Right - 3 - spot.X;
        var width = Math.Clamp(Pen.Measure(TextRole.Rules, name, size) + 3, 14, widest);
        var tab = spot with { Width = width, X = _layout.CentreTitle ? _layout.Title.CentreX - width / 2 : spot.X };
        _regions.Add(new(CardPart.RealName, tab));
        if (_face.HasNickname)
            AddLine(CardPart.RealName, "real name", TextRole.Rules, name, tab, size, true, SKColors.White, smallest: 1.7);
        return tab;
    }

    private void PrepareStats()
    {
        _regions.Add(new(CardPart.Stats, _layout.Stats));
        if (_layout.HasStackedStats && _face.Stats.Split('/') is [var power, var toughness])
        {
            var half = _layout.Stats with { Height = _layout.Stats.Height / 2 };
            AddLine(CardPart.Stats, "bottom corner", _layout.Letters.Stats, power, half, _layout.Letters.StatsSize, true, _layout.StatsBox?.Ink, smallest: 1.2);
            AddLine(CardPart.Stats, "bottom corner", _layout.Letters.Stats, toughness, half with { Y = half.Bottom }, _layout.Letters.StatsSize, true, _layout.StatsBox?.Ink, smallest: 1.2);
        }
        else if (_face.Stats.Length > 0)
            AddLine(CardPart.Stats, "bottom corner", _layout.Letters.Stats, _face.Stats, _layout.Stats, _layout.Letters.StatsSize, true, _layout.StatsBox?.Ink);
    }

    private void PrepareSmallPrint()
    {
        const double size = 1.75;
        var area = _layout.SmallPrint;
        _regions.Add(new(CardPart.Artist, area with { Height = area.Height / 2 }));
        var artist = _face.Artist.Trim();
        var ink = _layout.SmallPrintInk;
        var width = area.Width;
        if (artist.Length > 0)
            _lines.Add(FitLine(_layout.Letters.SmallPrint, $"{_layout.Letters.ArtistBefore}{artist}", area.X, area.Y + 1.75, width, size, size * .8, ink) with { IsShadowed = true, IsEdged = _layout.HasPrintOnArt });
        _lines.Add(FitLine(_layout.Letters.SmallPrint, SmallPrintLine, area.X, area.Y + 4.1, width, size, size * .8, ink) with { IsShadowed = true, IsEdged = _layout.HasPrintOnArt });
    }

    private void AddLine(CardPart part, string what, TextRole role, string text, RectMm box, double size, bool isCentred, SKColor? ink = null, double smallest = 2)
    {
        if (text.Length == 0) return;
        if (_layout.Letters.HasCapitals && part != CardPart.RealName)
            text = text.ToUpperInvariant();
        var line = FitLine(role, text, 0, 0, box.Width - 2 * Inset, size, smallest, ink);
        var width = Pen.Measure(role, line.Text, line.Size) * line.Squeeze;
        _lines.Add(line with
        {
            IsShadowed = part is not CardPart.RealName,
            X = isCentred ? box.CentreX - width / 2 : box.X + Inset,
            Baseline = box.CentreY + line.Size * Pen.CapHeight / 2,
        });
        if (line.Text != text)
            _warnings.Add(new(part, $"The {what} is too long to fit, so the end is cut off."));
        else if (line.Squeeze < .8 || (line.Size < ReadableSize && size > ReadableSize))
            _warnings.Add(new(part, $"The {what} is long, so it's printed very small."));
    }

    /// <summary>Makes a line fit by shrinking it, then narrowing the letters, then cutting off the end.</summary>
    private static Line FitLine(TextRole role, string text, double x, double baseline, double width, double size, double smallest, SKColor? ink)
    {
        var natural = Pen.Measure(role, text, size);
        if (natural <= width)
            return new(role, text, x, baseline, size, 1, ink);
        var shrunk = Math.Max(smallest, size * width / natural);
        var squeeze = Math.Min(1, width / Pen.Measure(role, text, shrunk));
        const double narrowest = .7;
        if (squeeze >= narrowest)
            return new(role, text, x, baseline, shrunk, squeeze, ink);

        var letters = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        var count = letters.Length - 1;
        while (count > 1 && Pen.Measure(role, text[..letters[count]].TrimEnd() + "…", shrunk) * narrowest > width)
            count--;
        return new(role, text[..letters[Math.Max(0, count)]].TrimEnd() + "…", x, baseline, shrunk, narrowest, ink);
    }

    private void CheckText()
    {
        if (!_layout.HasText)
            return;
        if (!_block.Fits)
            _warnings.Add(new(CardPart.Text, "There is too much text to fit on the card. Shorten it, or it will print over other parts."));
        else if (_block.Size < ReadableSize)
            _warnings.Add(new(CardPart.Text, "There is so much text that it's shrunk too small to read comfortably."));
        WarnAboutUnknown(SymbolsIn(_face.RulesText + "\n" + _face.FlavorText), CardPart.Text);
    }

    private void WarnAboutUnknown(IEnumerable<string> codes, CardPart part)
    {
        foreach (var code in codes.Where(c => !ManaSymbols.IsKnown(c)).Distinct())
            _warnings.Add(new(part, $"{{{code}}} isn't a symbol this app knows, so its letters are shown in a box."));
    }

    private static IEnumerable<string> SymbolsIn(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (ManaText.SymbolAt(text, i) is { } symbol)
                yield return symbol.Code;
        }
    }

    private void DrawCost(SKCanvas canvas)
    {
        var codes = ManaText.Cost(_face.ManaCost);
        if (codes.Count == 0) return;
        if (_layout.CostSpots is { } spots)
        {
            // A longer cost than there are places for keeps to the last few, closer together.
            for (var i = 0; i < codes.Count; i++)
            {
                var spot = spots[Math.Min(i, spots.Count - 1)];
                var down = Math.Max(0, i - spots.Count + 1) * CostSize;
                DrawShadow(spot.X, spot.Y + down, CostSize / 2);
                ManaSymbols.Draw(canvas, codes[i], spot.X - CostSize / 2, spot.Y + down, CostSize, _layout.Letters.Symbols);
            }
            return;
        }
        var natural = codes.Sum(c => ManaSymbols.Width(c) * CostSize + CostGap);
        var scale = _costWidth / natural; // a very long cost is drawn smaller
        var x = _layout.Title.Right - _layout.Letters.CostInset - _costWidth;
        foreach (var code in codes)
        {
            if (_layout.Letters.HasCostShadow)
            {
                var radius = CostSize * scale / 2;
                DrawShadow(x + radius, _layout.Title.CentreY, radius);
            }
            ManaSymbols.Draw(canvas, code, x, _layout.Title.CentreY, CostSize * scale, _layout.Letters.Symbols);
            x += (ManaSymbols.Width(code) * CostSize + CostGap) * scale;
        }

        void DrawShadow(double centreX, double centreY, double radius)
        {
            using var shadow = Pen.Fill(SKColors.Black);
            canvas.DrawCircle((float)(centreX - .1), (float)(centreY + .22), (float)radius, shadow);
        }
    }

    private void DrawRows(SKCanvas canvas, FramePalette colours)
    {
        if (!_layout.HasText) return;
        if (_layout.Real is { } real)
        {
            real.DrawRows(canvas, _layout, _block);
            _block.Draw(canvas, _layout.BoxInk);
            return;
        }
        canvas.Save();
        // Far too much text must not run over the small print or off the card.
        canvas.ClipRect(_layout.Text.ToSkia());
        var isLight = _layout.BoxInk.Red > 128;
        var rule = isLight ? colours.Panel.WithAlpha(120) : colours.Deep.WithAlpha(110);
        for (var i = 0; i < _block.Rows.Count; i++)
        {
            var (row, area) = _block.Rows[i];
            if (i > 0)
            {
                using var line = Pen.Line(rule, .18);
                var y = (float)(area.Y - _layout.Letters.RowGap / 2);
                // Flavour text gets a short centred rule; abilities are divided right across.
                var cut = row.IsFlavor && row.Badge is null ? area.Width * .3 : 0;
                canvas.DrawLine((float)(area.X + cut), y, (float)(area.Right - cut), y, line);
            }
            if (row.Badge is { } badge)
                DrawBadge(canvas, badge, new RectMm(area.X - .7, area.CentreY - 1.9, _layout.Letters.BadgeWidth - .5, 3.8), colours);
        }
        _block.Draw(canvas, _layout.BoxInk);
        canvas.Restore();
    }

    private static void DrawBadge(SKCanvas canvas, string text, RectMm area, FramePalette colours)
    {
        using var shape = Pen.Facet(area, 0, 1.9, 1.9, 0);
        Pen.Shape(canvas, shape, colours.Deep);
        var width = Pen.Measure(TextRole.Symbol, text, 2.7);
        var size = Math.Min(2.7, 2.7 * (area.Width - 1.9) / width);
        width = Pen.Measure(TextRole.Symbol, text, size);
        Pen.Text(canvas, TextRole.Symbol, text, area.CentreX - .4 - width / 2, area.CentreY + size * .35, size, SKColors.White);
    }

    private void DrawStatsBox(SKCanvas canvas, FramePalette colours)
    {
        if (_face.Stats.Length == 0) return;
        if (_layout.Real is { } real)
        {
            real.DrawCorner(canvas);
            return;
        }
        var a = _layout.Stats;
        using var shape = _face.StatsKind switch
        {
            // A long gem for loyalty, a shield for defense and a cut box for power and toughness.
            StatsKind.Loyalty => Pen.Facet(a, a.Height / 2),
            StatsKind.Defense => Pen.Polygon((a.X + 1.5, a.Y), (a.Right - 1.5, a.Y), (a.Right - 1.5, a.Y + 3.4), (a.CentreX, a.Bottom + .4), (a.X + 1.5, a.Y + 3.4)),
            _ => Pen.Facet(a, 1.3),
        };
        var isLight = _layout.BoxInk.Red > 128;
        var fill = _layout.StatsBox?.Fill ?? (isLight ? new SKColor(0x12, 0x13, 0x18, 235) : colours.Panel);
        var edge = _layout.StatsBox?.Edge ?? (isLight ? Pen.Mix(colours.Ground, SKColors.White, .25) : colours.Deep);
        Pen.Shape(canvas, shape, fill, edge, .4);
    }
}

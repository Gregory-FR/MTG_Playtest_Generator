using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>
/// Reads plain shapes, flat or shaded, from an SVG and nothing else. Links, scripts, style sheets and
/// anything it doesn't know are never followed or run: the file is refused.
/// </summary>
internal static partial class SimpleSvg
{
    private const string Svg = "http://www.w3.org/2000/svg";
    private static readonly HashSet<string> Ignored = ["defs", "metadata", "title", "desc", "linearGradient", "radialGradient"];
    private static readonly HashSet<string> Gradients = ["linearGradient", "radialGradient"];

    /// <exception cref="InvalidDataException">The file holds something other than plain shapes.</exception>
    public static SKPicture Read(byte[] file)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(file), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = 1_000_000 });
            var root = XDocument.Load(reader).Root!;
            if (root.Name != XName.Get("svg", Svg)) throw new InvalidDataException("This isn't an SVG picture.");
            var view = (string?)root.Attribute("viewBox") is { } box && Numbers(box) is [var x, var y, var width, var height]
                ? SKRect.Create(x, y, width, height)
                : new SKRect(0, 0, Length(root, "width"), Length(root, "height"));

            using var recorder = new SKPictureRecorder();
            var canvas = recorder.BeginRecording(new SKRect(0, 0, view.Width, view.Height));
            canvas.Translate(-view.Left, -view.Top);
            var named = root.Descendants().Where(e => e.Name.NamespaceName == Svg && e.Attribute("id") is not null)
                .GroupBy(e => (string)e.Attribute("id")!).ToDictionary(g => g.Key, g => g.First());
            DrawChildren(canvas, root, Paint.Default, named, 0);
            return recorder.EndRecording();
        }
        catch (Exception e) when (e is XmlException or FormatException)
        {
            throw new InvalidDataException("An SVG picture can't be read.", e);
        }
    }

    /// <summary>How to paint a shape. Shapes take it from the group they are in unless they say otherwise.</summary>
    private sealed record Paint(string Fill, bool IsEvenOdd, string Stroke, float StrokeWidth, string Join, string Cap, float FillOpacity, float StrokeOpacity)
    {
        public static readonly Paint Default = new("#000000", false, "none", 1, "miter", "butt", 1, 1);
    }

    private static void DrawChildren(SKCanvas canvas, XElement parent, Paint paint, IReadOnlyDictionary<string, XElement> named, int copies)
    {
        paint = Read(parent, paint);
        foreach (var element in parent.Elements())
            Draw(canvas, element, paint, named, copies);
    }

    private static void Draw(SKCanvas canvas, XElement element, Paint paint, IReadOnlyDictionary<string, XElement> named, int copies)
    {
        var name = element.Name.LocalName;
        if (element.Name.NamespaceName != Svg || Ignored.Contains(name) || Value(element, "display") == "none") return;
        canvas.Save();
        canvas.Concat(Transform((string?)element.Attribute("transform")));
        var opacity = Value(element, "opacity") is { } o ? Single(o) : 1;
        using var faded = new SKPaint { Color = SKColors.Black.WithAlpha(Alpha(opacity)) };
        if (opacity < 1) canvas.SaveLayer(faded);
        if (name == "g")
        {
            DrawChildren(canvas, element, paint, named, copies);
        }
        else if (name == "use")
        {
            // A copy of another shape in the same file. A few deep is plenty, and stops a copy of itself.
            if (Target(element) is not { } id || !named.TryGetValue(id, out var shape) || copies >= 4) throw new InvalidDataException("This SVG copies a shape it hasn't got.");
            canvas.Translate(Length(element, "x"), Length(element, "y"));
            Draw(canvas, shape, Read(element, paint), named, copies + 1);
        }
        else
        {
            DrawShape(canvas, element, Read(element, paint), named);
        }
        if (opacity < 1) canvas.Restore();
        canvas.Restore();
    }

    /// <summary>The part of this same file an element points at. Never anything outside it.</summary>
    private static string? Target(XElement element) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value is ['#', .. var id] ? id : null;

    private static void DrawShape(SKCanvas canvas, XElement element, Paint paint, IReadOnlyDictionary<string, XElement> named)
    {
        using var path = element.Name.LocalName switch
        {
            "path" => SKPath.ParseSvgPathData((string?)element.Attribute("d") ?? "") ?? throw new InvalidDataException("An SVG shape can't be read."),
            "circle" => Oval(Length(element, "cx"), Length(element, "cy"), Length(element, "r"), Length(element, "r")),
            "ellipse" => Oval(Length(element, "cx"), Length(element, "cy"), Length(element, "rx"), Length(element, "ry")),
            "rect" => Box(SKRect.Create(Length(element, "x"), Length(element, "y"), Length(element, "width"), Length(element, "height")), Length(element, "rx"), Length(element, "ry")),
            "polygon" => Polygon(Numbers((string?)element.Attribute("points") ?? "")),
            var other => throw new InvalidDataException($"This SVG uses \"{other}\", which isn't a plain shape."),
        };
        path.FillType = paint.IsEvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
        using var fill = Colour(paint.Fill, paint.FillOpacity, path.Bounds, named);
        if (fill is not null) canvas.DrawPath(path, fill);

        using var stroke = Colour(paint.Stroke, paint.StrokeOpacity, path.Bounds, named);
        if (stroke is null || paint.StrokeWidth <= 0) return;
        stroke.Style = SKPaintStyle.Stroke;
        stroke.StrokeWidth = paint.StrokeWidth;
        stroke.StrokeJoin = paint.Join switch { "round" => SKStrokeJoin.Round, "bevel" => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter };
        stroke.StrokeCap = paint.Cap switch { "round" => SKStrokeCap.Round, "square" => SKStrokeCap.Square, _ => SKStrokeCap.Butt };
        canvas.DrawPath(path, stroke);
    }

    /// <summary>A flat colour or one of the file's own gradients. Null for none.</summary>
    private static SKPaint? Colour(string text, float opacity, SKRect shape, IReadOnlyDictionary<string, XElement> named)
    {
        if (text == "none") return null;
        if (!text.StartsWith("url(", StringComparison.Ordinal))
        {
            var flat = Pen.Fill(Flat(text));
            flat.Color = flat.Color.WithAlpha(Alpha(opacity));
            return flat;
        }

        var chain = new List<XElement>();
        for (var id = text[4..].Split(')')[0].Trim('"', '\'', ' ').TrimStart('#'); id is not null && named.TryGetValue(id, out var next) && Gradients.Contains(next.Name.LocalName) && !chain.Contains(next);)
        {
            chain.Add(next);
            id = Target(next);
        }
        if (chain.Count == 0) throw new InvalidDataException("This SVG uses a colour the app doesn't know.");

        var stops = chain.Select(g => g.Elements(XName.Get("stop", Svg)).ToArray()).FirstOrDefault(s => s.Length > 0) ?? throw new InvalidDataException("An SVG gradient has no colours.");
        var colours = stops.Select(s => Flat(Value(s, "stop-color") ?? "black").WithAlpha(Alpha(Value(s, "stop-opacity") is { } o ? Single(o) : 1))).ToArray();
        var places = stops.Select(s => (string?)s.Attribute("offset") is { } at ? Share(at) : 0).ToArray();
        var isOnPage = Own("gradientUnits") == "userSpaceOnUse";
        var place = Transform(Own("gradientTransform"));
        if (!isOnPage)
            place = SKMatrix.CreateTranslation(shape.Left, shape.Top).PreConcat(SKMatrix.CreateScale(shape.Width, shape.Height)).PreConcat(place);
        var mode = Own("spreadMethod") switch { "reflect" => SKShaderTileMode.Mirror, "repeat" => SKShaderTileMode.Repeat, _ => SKShaderTileMode.Clamp };

        SKShader shader;
        if (chain[0].Name.LocalName == "linearGradient")
        {
            shader = SKShader.CreateLinearGradient(new(At("x1", 0), At("y1", 0)), new(At("x2", 1), At("y2", 0)), colours, places, mode, place);
        }
        else
        {
            var centre = new SKPoint(At("cx", .5f), At("cy", .5f));
            shader = SKShader.CreateTwoPointConicalGradient(new(At("fx", centre.X), At("fy", centre.Y)), 0, centre, At("r", .5f), colours, places, mode, place);
        }
        using (shader)
            return new SKPaint { IsAntialias = true, Shader = shader, Color = SKColors.Black.WithAlpha(Alpha(opacity)) };

        string? Own(string name) => chain.Select(g => (string?)g.Attribute(name)).FirstOrDefault(v => v is not null);
        float At(string name, float usual) => Own(name) is { } v ? Share(v) : usual;
    }

    private static SKColor Flat(string text)
    {
        if (text.StartsWith("rgb(", StringComparison.Ordinal) && Numbers(text) is [var r, var g, var b])
            return text.Contains('%') ? new((byte)(r * 2.55f), (byte)(g * 2.55f), (byte)(b * 2.55f)) : new((byte)r, (byte)g, (byte)b);
        return text switch
        {
            "white" => SKColors.White,
            "black" or "currentColor" => SKColors.Black,
            ['#', ..] when SKColor.TryParse(text, out var parsed) => parsed,
            _ => throw new InvalidDataException("This SVG uses a colour the app doesn't know."),
        };
    }

    private static byte Alpha(float share) => (byte)Math.Round(Math.Clamp(share, 0, 1) * 255);
    private static float Single(string text) => Numbers(text) is [var first, ..] ? first : throw new FormatException();
    private static float Share(string text) => text.Contains('%') ? Single(text) / 100 : Single(text);

    private static SKPath Oval(float x, float y, float across, float down)
    {
        using var oval = new SKPathBuilder();
        oval.AddOval(new SKRect(x - across, y - down, x + across, y + down));
        return oval.Detach();
    }

    private static SKPath Box(SKRect area, float across, float down)
    {
        using var box = new SKPathBuilder();
        box.AddRoundRect(new SKRoundRect(area, across > 0 ? across : down, down > 0 ? down : across));
        return box.Detach();
    }

    private static SKPath Polygon(float[] points) =>
        Pen.Polygon([.. points.Chunk(2).Where(p => p.Length == 2).Select(p => ((double)p[0], (double)p[1]))]);

    private static Paint Read(XElement element, Paint above) => new(
        Value(element, "fill") ?? above.Fill,
        Value(element, "fill-rule") is { } rule ? rule == "evenodd" : above.IsEvenOdd,
        Value(element, "stroke") ?? above.Stroke,
        Value(element, "stroke-width") is { } width ? Single(width) : above.StrokeWidth,
        Value(element, "stroke-linejoin") ?? above.Join,
        Value(element, "stroke-linecap") ?? above.Cap,
        Value(element, "fill-opacity") is { } fill ? Single(fill) : above.FillOpacity,
        Value(element, "stroke-opacity") is { } stroke ? Single(stroke) : above.StrokeOpacity);

    /// <summary>A setting from an element's style, or else from the attribute of that name.</summary>
    private static string? Value(XElement element, string name) =>
        ((string?)element.Attribute("style") ?? "").Split(';').Select(s => s.Split(':', 2, StringSplitOptions.TrimEntries)).LastOrDefault(s => s.Length == 2 && s[0] == name)?[1]
        ?? ((string?)element.Attribute(name))?.Trim();

    private static SKMatrix Transform(string? text)
    {
        var all = SKMatrix.Identity;
        foreach (Match step in Step().Matches(text ?? ""))
        {
            var n = Numbers(step.Groups[2].Value);
            var next = (step.Groups[1].Value, n.Length) switch
            {
                ("translate", 1) => SKMatrix.CreateTranslation(n[0], 0),
                ("translate", 2) => SKMatrix.CreateTranslation(n[0], n[1]),
                ("scale", 1) => SKMatrix.CreateScale(n[0], n[0]),
                ("scale", 2) => SKMatrix.CreateScale(n[0], n[1]),
                ("rotate", 1) => SKMatrix.CreateRotationDegrees(n[0]),
                ("rotate", 3) => SKMatrix.CreateRotationDegrees(n[0], n[1], n[2]),
                ("matrix", 6) => new SKMatrix(n[0], n[2], n[4], n[1], n[3], n[5], 0, 0, 1),
                _ => throw new InvalidDataException("This SVG moves a shape in a way the app doesn't know."),
            };
            all = all.PreConcat(next);
        }
        return all;
    }

    private static float Length(XElement element, string name) => (string?)element.Attribute(name) is { } text && Numbers(text) is [var first, ..] ? first : 0;

    private static float[] Numbers(string text) => [.. Number().Matches(text).Select(m => float.Parse(m.Value, CultureInfo.InvariantCulture))];

    [GeneratedRegex(@"[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@"([a-zA-Z]+)\s*\(([^)]*)\)")]
    private static partial Regex Step();
}

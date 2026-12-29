using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>
/// Reads plain filled shapes from an SVG and nothing else. Links, scripts, styles sheets and
/// anything it doesn't know are never followed or run: the file is refused.
/// </summary>
internal static partial class SimpleSvg
{
    private const string Svg = "http://www.w3.org/2000/svg";
    private static readonly HashSet<string> Ignored = ["defs", "metadata", "title", "desc"];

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
            DrawChildren(canvas, root, SKColors.Black, isEvenOdd: false);
            return recorder.EndRecording();
        }
        catch (Exception e) when (e is XmlException or FormatException)
        {
            throw new InvalidDataException("An SVG picture can't be read.", e);
        }
    }

    private static void DrawChildren(SKCanvas canvas, XElement parent, SKColor? fill, bool isEvenOdd)
    {
        (fill, isEvenOdd) = Paint(parent, fill, isEvenOdd);
        foreach (var element in parent.Elements())
        {
            var name = element.Name.LocalName;
            if (element.Name.NamespaceName != Svg || Ignored.Contains(name)) continue;
            canvas.Save();
            canvas.Concat(Transform((string?)element.Attribute("transform")));
            if (name == "g")
                DrawChildren(canvas, element, fill, isEvenOdd);
            else
                DrawShape(canvas, element, Paint(element, fill, isEvenOdd));
            canvas.Restore();
        }
    }

    private static void DrawShape(SKCanvas canvas, XElement element, (SKColor? Fill, bool IsEvenOdd) paint)
    {
        using var path = element.Name.LocalName switch
        {
            "path" => SKPath.ParseSvgPathData((string?)element.Attribute("d") ?? "") ?? throw new InvalidDataException("An SVG shape can't be read."),
            "circle" => Circle(Length(element, "cx"), Length(element, "cy"), Length(element, "r")),
            "polygon" => Polygon(Numbers((string?)element.Attribute("points") ?? "")),
            var other => throw new InvalidDataException($"This SVG uses \"{other}\", which isn't a plain shape."),
        };
        if (paint.Fill is not { } colour) return;
        path.FillType = paint.IsEvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
        using var fill = Pen.Fill(colour);
        canvas.DrawPath(path, fill);
    }

    private static SKPath Circle(float x, float y, float radius)
    {
        using var circle = new SKPathBuilder();
        circle.AddCircle(x, y, radius);
        return circle.Detach();
    }

    private static SKPath Polygon(float[] points) =>
        Pen.Polygon([.. points.Chunk(2).Where(p => p.Length == 2).Select(p => ((double)p[0], (double)p[1]))]);

    private static (SKColor? Fill, bool IsEvenOdd) Paint(XElement element, SKColor? fill, bool isEvenOdd)
    {
        var style = ((string?)element.Attribute("style") ?? "").Split(';').Select(s => s.Split(':', 2, StringSplitOptions.TrimEntries)).Where(s => s.Length == 2).ToLookup(s => s[0], s => s[1]);
        if (Value("fill") is { } colour)
            fill = colour == "none" ? null : SKColor.TryParse(colour, out var parsed) ? parsed : colour switch { "white" => SKColors.White, "black" => SKColors.Black, _ => throw new InvalidDataException("This SVG uses a colour the app doesn't know.") };
        return (fill, Value("fill-rule") is { } rule ? rule == "evenodd" : isEvenOdd);

        string? Value(string name) => style[name].LastOrDefault() ?? (string?)element.Attribute(name);
    }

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

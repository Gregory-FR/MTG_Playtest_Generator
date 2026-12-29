using System.Collections.Concurrent;
using Playtest.Core.Layout;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>The real set symbols, in the colour of the card's rarity.</summary>
internal sealed class SetSymbols(IFramePack pack, FrameParts parts)
{
    private const string Folder = "img/setSymbols/official/";

    /// <summary>The usual height on a card, and the widest one may be. Millimetres.</summary>
    private const double Height = 3.7, Widest = 7.4;

    // These only look like the promos or tokens of another set.
    private static readonly HashSet<string> Unrelated = ["pss1", "pss2", "pss3", "pltc", "pmic", "ph17", "pana", "pidw", "phop"];

    private readonly ConcurrentDictionary<string, SKPicture> _open = new();

    /// <summary>The symbol's file, or null if the pack hasn't got it.</summary>
    /// <param name="symbol">A set's code and a rarity letter, such as khm-m.</param>
    public string? FileFor(string symbol)
    {
        if (symbol.Split('-') is not [{ Length: > 0 } set, var rarity]) return null;
        // Promos and tokens have codes of their own but wear the symbol of their set.
        string[] sets = set.Length == 4 && set[0] is ('p' or 't') && !Unrelated.Contains(set) ? [set, set[1..]] : [set];
        string[] rarities = [rarity, "r", "m", "u", "c", "s"];
        return (from s in sets from r in rarities from kind in new[] { "svg", "png" } select $"{Folder}{s}-{r}.{kind}").FirstOrDefault(pack.Names.Contains);
    }

    /// <summary>How wide the symbol is on a card.</summary>
    public double WidthOf(string file) => Size(file) is var (width, height) ? width * Scale(width, height) : 0;

    /// <summary>Draws the symbol with its right side at the end of a type line, or in the middle of a spot made for it.</summary>
    public void Draw(SKCanvas canvas, string file, RectMm area, bool isCentred)
    {
        var (width, height) = Size(file);
        var scale = Scale(width, height);
        if (isCentred)
            scale = Math.Min(scale, Math.Min(area.Width / width, area.Height / height));
        var place = new RectMm(isCentred ? area.CentreX - width * scale / 2 : area.Right - width * scale, area.CentreY - height * scale / 2, width * scale, height * scale);
        if (!IsDrawing(file))
        {
            canvas.DrawImage(parts.Picture(file), place.ToSkia(), CustomCardRenderer.Shrinking);
            return;
        }
        canvas.Save();
        canvas.Translate((float)place.X, (float)place.Y);
        canvas.Scale((float)scale);
        canvas.DrawPicture(Open(file));
        canvas.Restore();
    }

    private static double Scale(double width, double height) => Math.Min(Height / height, Widest / width);

    private (double Width, double Height) Size(string file)
    {
        if (!IsDrawing(file))
            return (parts.Picture(file).Width, parts.Picture(file).Height);
        var area = Open(file).CullRect;
        return (area.Width, area.Height);
    }

    private static bool IsDrawing(string file) => file.EndsWith(".svg", StringComparison.Ordinal);
    private SKPicture Open(string file) => _open.GetOrAdd(file, name => SimpleSvg.Read(pack.Read(name)));
}

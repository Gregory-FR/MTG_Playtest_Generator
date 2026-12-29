using System.Collections.Concurrent;
using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>The real mana symbols.</summary>
internal sealed class SymbolSheet(IFramePack pack)
{
    private const string Folder = "img/manaSymbols/";
    private readonly ConcurrentDictionary<string, SKPicture> _open = new();

    /// <summary>The symbol's file, or null if the pack hasn't got it.</summary>
    public string? FileFor(string code)
    {
        var name = Folder + code.ToUpperInvariant() switch
        {
            "Q" => "untap",
            "½" => "half",
            "∞" => "inf",
            _ => code.Replace("/", "").ToLowerInvariant(),
        } + ".svg";
        return pack.Names.Contains(name) ? name : null;
    }

    /// <returns>False if the pack hasn't got this symbol.</returns>
    public bool Draw(SKCanvas canvas, string code, double x, double centreY, double size)
    {
        if (FileFor(code) is not { } file) return false;
        var picture = _open.GetOrAdd(file, name => SimpleSvg.Read(pack.Read(name)));
        var area = picture.CullRect;
        canvas.Save();
        canvas.Translate((float)x, (float)(centreY - size / 2));
        canvas.Scale((float)size / Math.Max(area.Width, area.Height));
        canvas.DrawPicture(picture);
        canvas.Restore();
        return true;
    }
}

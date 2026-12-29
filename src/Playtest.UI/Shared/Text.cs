using System.Globalization;
using System.Reflection;

namespace Playtest.UI.Shared;

internal static class Text
{
    /// <summary>The start of the commit this was built from, the same as the start window shows.</summary>
    public static string Version { get; } =
        typeof(Text).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+') is [_, { Length: >= 7 } commit]
            ? commit[..7] : "unknown";

    public static string Cards(int count) => count == 1 ? "1 card" : $"{count} cards";

    /// <summary>A number for SVG, which always needs a full stop whatever the PC's region.</summary>
    public static string Svg(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>A picture as an address an image tag can show.</summary>
    public static string ImageAddress(byte[] png) => $"data:image/png;base64,{Convert.ToBase64String(png)}";

    /// <summary>Breaks a name into short lines so it fits on a card.</summary>
    public static IReadOnlyList<string> Wrap(string text, int width, int maxLines)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(w => w.Chunk(width)).Select(c => new string(c)))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                lines.Add(line);
                line = "";
            }
            line = line.Length == 0 ? word : $"{line} {word}";
        }
        if (line.Length > 0) lines.Add(line);
        if (lines.Count <= maxLines) return lines;
        return [.. lines.Take(maxLines - 1), lines[maxLines - 1] + "…"];
    }
}

using System.Globalization;
using System.Text;

namespace Playtest.Core.Storage;

/// <summary>Turns any card or project name into one Windows accepts as a file or folder name.</summary>
public static class SafeFileName
{
    private static readonly HashSet<string> Reserved = new(
        [
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            .. "123456789¹²³".SelectMany(n => new[] { $"COM{n}", $"LPT{n}" }),
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <param name="fallback">Used when nothing in the name can be kept.</param>
    public static string From(string name, string fallback, int maxLength = 60)
    {
        var safe = new StringBuilder();
        foreach (var rune in name.EnumerateRunes())
        {
            if (IsInvisible(rune))
                continue;
            if (safe.Length + rune.Utf16SequenceLength > maxLength)
                break;
            if (rune.Value == '"')
                safe.Append('\'');
            else if (rune.IsAscii && "<>:/\\|?*".Contains((char)rune.Value))
                AppendDash(safe);
            else
                safe.Append(rune);
        }

        // Windows silently drops dots and spaces at the end, so the name would not match.
        var result = safe.ToString().Trim().TrimEnd('.', ' ');
        if (result.Trim('-', ' ').Length == 0)
            return fallback;

        // "CON.txt" is just as reserved as "CON".
        var stem = result.Split('.')[0].TrimEnd();
        return Reserved.Contains(stem) ? "_" + result : result;
    }

    // "Fire // Ice" reads better as "Fire - Ice" than with two dashes.
    private static void AppendDash(StringBuilder text)
    {
        if (text.Length == 0 || text[^1] != '-')
            text.Append('-');
    }

    // These include marks that reverse the text, which can disguise what a file is.
    private static bool IsInvisible(Rune rune) => Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.Control or UnicodeCategory.Format or
        UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}

using System.Collections.Concurrent;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

public enum TextRole { Title, Rules, RulesItalic, SmallPrint, Symbol }

/// <summary>
/// The only place that chooses fonts. The app brings none of its own, so it uses the first
/// of these that the PC has, and text can look a little different from one PC to another.
/// </summary>
internal static class CardFonts
{
    private static readonly string[] Serif = ["Cambria", "Caladea", "Constantia", "Georgia", "Charter", "Bitstream Charter", "Liberation Serif", "Times New Roman", "DejaVu Serif"];
    private static readonly string[] Sans = ["Segoe UI", "Carlito", "Inter", "Helvetica Neue", "Arial", "Liberation Sans", "DejaVu Sans"];

    private static readonly Dictionary<TextRole, SKTypeface> Chosen = new()
    {
        [TextRole.Title] = Find(Serif, SKFontStyle.Bold),
        [TextRole.Rules] = Find(Serif, SKFontStyle.Normal),
        [TextRole.RulesItalic] = Find(Serif, SKFontStyle.Italic),
        [TextRole.SmallPrint] = Find(Sans, SKFontStyle.Normal),
        [TextRole.Symbol] = Find(Sans, SKFontStyle.Bold),
    };

    private static readonly ConcurrentDictionary<(TextRole, int), SKTypeface> ForCharacter = new();

    /// <summary>Splits text where the font has to change because the first choice lacks a character.</summary>
    public static IEnumerable<(SKTypeface Typeface, string Text)> Runs(TextRole role, string text)
    {
        var first = Chosen[role];
        if (Has(first, text))
        {
            yield return (first, text);
            yield break;
        }

        SKTypeface? current = null;
        var start = 0;
        for (var i = 0; i < text.Length;)
        {
            // A half character left by a broken paste still has to be drawn as something.
            var isWhole = System.Text.Rune.TryGetRuneAt(text, i, out var rune);
            var next = isWhole ? ForCharacter.GetOrAdd((role, rune.Value), Substitute) : first;
            if (current is not null && next != current)
            {
                yield return (current, text[start..i]);
                start = i;
            }
            current = next;
            i += isWhole ? rune.Utf16SequenceLength : 1;
        }
        if (current is not null)
            yield return (current, text[start..]);
    }

    private static bool Has(SKTypeface typeface, string text)
    {
        using var font = new SKFont(typeface);
        return font.ContainsGlyphs(text);
    }

    private static SKTypeface Substitute((TextRole Role, int Character) key)
    {
        var first = Chosen[key.Role];
        return Has(first, char.ConvertFromUtf32(key.Character))
            ? first
            : SKFontManager.Default.MatchCharacter(null, first.FontStyle, null, key.Character) ?? first;
    }

    private static SKTypeface Find(string[] families, SKFontStyle style)
    {
        foreach (var family in families)
        {
            // Some systems answer with a different font instead of saying no.
            if (SKFontManager.Default.MatchFamily(family, style) is { } found && found.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase))
                return found;
        }
        return SKFontManager.Default.MatchFamily(null, style) ?? SKTypeface.Default;
    }
}

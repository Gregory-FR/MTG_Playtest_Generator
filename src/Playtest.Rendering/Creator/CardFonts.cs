using System.Collections.Concurrent;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

internal enum TextRole
{
    Title, Rules, RulesItalic, SmallPrint, Symbol,

    // Used only by frames from the frame pack, which brings these fonts with it.
    Beleren, BelerenCaps, Plantin, PlantinItalic, Matrix, Medieval, Gotham, Typewriter, GillSans,
}

/// <summary>
/// The only place that chooses fonts. Apart from the frame pack's, the app uses the first of
/// these that the PC has, so text can look a little different from one PC to another.
/// </summary>
internal static class CardFonts
{
    private static readonly string[] Serif = ["Cambria", "Caladea", "Constantia", "Georgia", "Charter", "Bitstream Charter", "Liberation Serif", "Times New Roman", "DejaVu Serif"];
    private static readonly string[] Sans = ["Segoe UI", "Carlito", "Inter", "Helvetica Neue", "Arial", "Liberation Sans", "DejaVu Sans"];

    private static readonly ConcurrentDictionary<TextRole, SKTypeface> Chosen = new()
    {
        [TextRole.Title] = Find(Serif, SKFontStyle.Bold),
        [TextRole.Rules] = Find(Serif, SKFontStyle.Normal),
        [TextRole.RulesItalic] = Find(Serif, SKFontStyle.Italic),
        [TextRole.SmallPrint] = Find(Sans, SKFontStyle.Normal),
        [TextRole.Symbol] = Find(Sans, SKFontStyle.Bold),
    };

    private static readonly ConcurrentDictionary<(TextRole, int), SKTypeface> ForCharacter = new();

    /// <summary>Uses a font from the frame pack. The first one given for a role stays, so text already measured keeps its size.</summary>
    public static void Supply(TextRole role, Func<SKTypeface> open)
    {
        if (role < TextRole.Beleren)
            throw new ArgumentOutOfRangeException(nameof(role));
        Chosen.GetOrAdd(role, _ => open());
    }

    private static SKTypeface For(TextRole role) => Chosen.TryGetValue(role, out var font)
        ? font : throw new InvalidOperationException($"The {role} font hasn't been loaded.");

    /// <summary>Splits text where the font has to change because the first choice lacks a character.</summary>
    public static IEnumerable<(SKTypeface Typeface, string Text)> Runs(TextRole role, string text)
    {
        var first = For(role);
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
        var first = For(key.Role);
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

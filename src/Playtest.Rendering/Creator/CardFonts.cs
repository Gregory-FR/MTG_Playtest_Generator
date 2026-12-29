using System.Collections.Concurrent;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

internal enum TextRole
{
    Title, Rules, RulesItalic, SmallPrint, Symbol,

    // These come only with the frame pack.
    Beleren, BelerenCaps, Plantin, PlantinItalic, Matrix, Medieval, Gotham, Typewriter, GillSans,
}

// Apart from the frame pack's, each font is the first of these the PC has, so text can differ a little between PCs.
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

    // The first font given for a role stays, so text already measured keeps its size.
    public static void Supply(TextRole role, Func<SKTypeface> open)
    {
        if (role < TextRole.Beleren)
            throw new ArgumentOutOfRangeException(nameof(role));
        Chosen.GetOrAdd(role, _ => open());
    }

    private static SKTypeface For(TextRole role) => Chosen.TryGetValue(role, out var font)
        ? font : throw new InvalidOperationException($"The {role} font hasn't been loaded.");

    // A new run starts where the first choice lacks a character.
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
            // Half a character, left by a broken paste, still has to be drawn as something.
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
            // Some systems answer with a different font instead of none.
            if (SKFontManager.Default.MatchFamily(family, style) is { } found && found.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase))
                return found;
        }
        return SKFontManager.Default.MatchFamily(null, style) ?? SKTypeface.Default;
    }
}

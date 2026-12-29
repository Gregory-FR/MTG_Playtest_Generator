using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Playtest.Core.Cards;

public static partial class CardNames
{
    /// <summary>
    /// A form of the name for comparing. Capitals, accents, spaces and punctuation don't count,
    /// so "lim-dul's vault" is "Lim-Dûl's Vault" and "Fire/Ice" is "Fire // Ice".
    /// </summary>
    public static string Key(string name)
    {
        var key = new StringBuilder(name.Length);
        foreach (var c in name.Replace("Æ", "ae").Replace("æ", "ae").Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                key.Append(char.ToLowerInvariant(c));
        }
        return key.Length > 0 ? key.ToString() : name.Trim(); // a few joke cards are named only in symbols
    }

    /// <summary>Splits "4 Forest" or "4x Forest". A few cards start with a number themselves, but none with a short one on its own.</summary>
    public static (int Copies, string Name) WithCopies(string typed) =>
        CopiesFirst().Match(typed) is { Success: true } m
            ? (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value.Trim())
            : (1, typed.Trim());

    [GeneratedRegex(@"\A\s*([0-9]{1,3})[xX]?\s+(\S.*)\z")]
    private static partial Regex CopiesFirst();
}

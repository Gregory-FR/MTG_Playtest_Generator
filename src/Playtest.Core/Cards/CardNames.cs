using System.Globalization;
using System.Text;

namespace Playtest.Core.Cards;

public static class CardNames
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
}

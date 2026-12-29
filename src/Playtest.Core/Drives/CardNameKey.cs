using System.Globalization;
using System.Text;

namespace Playtest.Core.Drives;

// Ignores case, accents, spaces and punctuation.
internal static class CardNameKey
{
    public static string Exact(string name) => string.Concat(Words(name));

    // Also ignores a plural "s", so "Stomping Grounds" finds "Stomping Ground".
    public static string Loose(string name) => string.Concat(Words(name).Select(w => w is [.., not 's', 's'] && w.Length > 3 ? w[..^1] : w));

    private static List<string> Words(string name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in name.Replace("&", " and ", StringComparison.Ordinal).Normalize(NormalizationForm.FormKD))
        {
            if (char.IsLetterOrDigit(c))
                word.Append(Plain(char.ToLowerInvariant(c)));
            else if (!IsInsideWord(c) && word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        if (word.Length > 0) words.Add(word.ToString());
        return words;
    }

    private static bool IsInsideWord(char c) =>
        c is '\'' or '’' or '‘' or '`' or '´' or 'ʼ' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;

    // Letters that Unicode doesn't split into a plain one and an accent.
    private static string Plain(char c) => c switch
    {
        'æ' => "ae",
        'œ' => "oe",
        'ø' => "o",
        'đ' or 'ð' => "d",
        'þ' => "th",
        'ł' => "l",
        'ı' => "i",
        'ß' => "ss",
        _ => c.ToString(),
    };
}

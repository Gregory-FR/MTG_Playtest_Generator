using System.Text.RegularExpressions;
using Playtest.Core.Settings;

namespace Playtest.Core.Drives;

/// <summary>
/// Suggests what a Drive holds from its file names. Art-only Drives credit the artist in brackets
/// on nearly every file; finished-card Drives leave them out or name a style. The person has the last word.
/// </summary>
public static partial class SourceKindGuess
{
    public static ArtSourceKind For(IEnumerable<DriveFile> files)
    {
        var labels = files.Where(f => f.Kind == DriveFileKind.Image).Select(f => ArtFileName.Parse(f.Name).Label).ToArray();
        return labels.Length > 0 && labels.Count(LooksLikePerson) * 2 > labels.Length ? ArtSourceKind.ArtOnly : ArtSourceKind.FinishedCards;
    }

    private static bool LooksLikePerson(string? label) =>
        label is not null && PersonName().IsMatch(label) && !StyleWord().IsMatch(label);

    [GeneratedRegex(@"\A\p{Lu}[\p{L}\p{M}.'’-]*(?: (?:\p{Lu}[\p{L}\p{M}.'’-]*|&|de|del|der|van|von|di|la|le)){1,6}(?:, .*)?\z")]
    private static partial Regex PersonName();

    [GeneratedRegex(@"\b(?:art|frame|border|borderless|bordered|showcase|extended|full|foil|etched|retro|modern|token|alt|alternate|custom|icon|style|version|secret|lair|promo|textless|japanese|english)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StyleWord();
}

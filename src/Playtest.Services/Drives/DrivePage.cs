using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Playtest.Services.Drives;

/// <summary>
/// Reads Google's simple folder page. Google doesn't document it, so anything unexpected is
/// skipped or refused, never guessed at. Nothing on the page is run or shown.
/// </summary>
internal static partial class DrivePage
{
    public const string PreviewHost = "lh3.googleusercontent.com";
    private const int MaxNameLength = 300;

    /// <summary>Returns null if this isn't a folder page.</summary>
    public static DriveFolder? Read(string html)
    {
        try
        {
            if (!html.Contains("flip-entries", StringComparison.Ordinal))
                return null;

            // Each entry runs until the next one starts, so a missing part can't be borrowed from a neighbour.
            var starts = EntryTag().Matches(html).ToArray();
            var entries = starts
                .Select((tag, i) => ReadEntry(tag.Value, html[tag.Index..(i + 1 < starts.Length ? starts[i + 1].Index : html.Length)]))
                .OfType<DriveEntry>()
                .ToArray();
            if (starts.Length > 0 && entries.Length == 0)
                return null;

            var name = PageTitle().Match(html) is { Success: true } title ? Clean(title.Groups[1].Value) : "";
            return new DriveFolder(name.Length > 0 ? name : "Google Drive folder", entries);
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static DriveEntry? ReadEntry(string tag, string block)
    {
        var name = EntryTitle().Match(block) is { Success: true } title ? Clean(title.Groups[1].Value) : "";
        var link = Link().Match(block) is { Success: true } a ? WebUtility.HtmlDecode(a.Groups[1].Value) : "";
        if (name.Length == 0)
            return null;

        if (FolderLink().Match(link) is { Success: true } folder)
            return new DriveEntry(folder.Groups[1].Value, name, DriveEntryKind.Folder);
        if (FileLink().Match(link) is { Success: true } file)
            return new DriveEntry(file.Groups[1].Value, name, DriveEntryKind.File, Preview(block));
        return EntryId().Match(tag) is { Success: true } id
            ? new DriveEntry(id.Groups[1].Value, name, DriveEntryKind.GoogleDocument)
            : null;
    }

    // Entries also carry a small file type icon, which comes from another host.
    private static string? Preview(string block) => Picture().Matches(block)
        .Select(m => WebUtility.HtmlDecode(m.Groups[1].Value))
        .FirstOrDefault(IsPreviewAddress);

    public static bool IsPreviewAddress(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == PreviewHost;

    /// <summary>Names are decoded, then stripped of tags' leftovers and of characters that could disguise them.</summary>
    private static string Clean(string html)
    {
        var text = WebUtility.HtmlDecode(Tag().Replace(html, "")).Normalize(NormalizationForm.FormC);
        text = Spaces().Replace(Invisible().Replace(text, ""), " ").Trim();
        return text.Length <= MaxNameLength ? text : text[..MaxNameLength];
    }

    private const int Timeout = 2000;

    [GeneratedRegex("""<div\b[^>]*\bclass="flip-entry"[^>]*>""", RegexOptions.None, Timeout)]
    private static partial Regex EntryTag();

    [GeneratedRegex("""\bid="entry-([A-Za-z0-9_-]{10,200})\x22""", RegexOptions.None, Timeout)]
    private static partial Regex EntryId();

    [GeneratedRegex("""<div\b[^>]*\bclass="flip-entry-title"[^>]*>(.*?)</div>""", RegexOptions.Singleline, Timeout)]
    private static partial Regex EntryTitle();

    [GeneratedRegex("<title>(.*?)</title>", RegexOptions.Singleline, Timeout)]
    private static partial Regex PageTitle();

    [GeneratedRegex("""<a\b[^>]*\bhref="([^"]*)\x22""", RegexOptions.None, Timeout)]
    private static partial Regex Link();

    [GeneratedRegex("""<img\b[^>]*\bsrc="([^"]*)\x22""", RegexOptions.None, Timeout)]
    private static partial Regex Picture();

    [GeneratedRegex(@"\Ahttps://drive\.google\.com/drive/(?:u/[0-9]+/)?folders/([A-Za-z0-9_-]{10,200})(?:[/?#]|\z)", RegexOptions.None, Timeout)]
    private static partial Regex FolderLink();

    [GeneratedRegex(@"\Ahttps://drive\.google\.com/file/(?:u/[0-9]+/)?d/([A-Za-z0-9_-]{10,200})(?:[/?#]|\z)", RegexOptions.None, Timeout)]
    private static partial Regex FileLink();

    [GeneratedRegex("<[^>]*>", RegexOptions.None, Timeout)]
    private static partial Regex Tag();

    [GeneratedRegex(@"[\p{Cc}\p{Cf}-[\s]]", RegexOptions.None, Timeout)]
    private static partial Regex Invisible();

    [GeneratedRegex(@"\s+", RegexOptions.None, Timeout)]
    private static partial Regex Spaces();
}

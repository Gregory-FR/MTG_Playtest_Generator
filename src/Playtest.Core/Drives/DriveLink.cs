using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Playtest.Core.Drives;

/// <summary>Reads the folder ID out of whatever the person pasted. Only the ID is ever kept or used.</summary>
public static partial class DriveLink
{
    private const string Help = "Paste the link to a shared Google Drive folder. It looks like https://drive.google.com/drive/folders/…";

    /// <param name="problem">Why it was refused, written for the person using the app.</param>
    public static bool TryReadFolderId(string text, [NotNullWhen(true)] out string? id, [NotNullWhen(false)] out string? problem)
    {
        (id, problem) = Read(text.Trim());
        return id is not null;
    }

    /// <summary>True for text shaped like a Drive ID. IDs can arrive in a project file, so they are checked before use.</summary>
    public static bool IsId(string text) => IdPattern().IsMatch(text);

    private static (string? Id, string? Problem) Read(string text)
    {
        if (text.Length == 0) return (null, Help);
        if (IsId(text)) return (text, null);

        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var link) || link.Scheme is not ("https" or "http"))
            return (null, $"That isn't a link the app can read. {Help}");
        if (!link.IsDefaultPort || link.UserInfo.Length > 0 || !link.Host.Equals("drive.google.com", StringComparison.OrdinalIgnoreCase))
            return (null, $"That link isn't to Google Drive. {Help}");
        if (FilePath().IsMatch(link.AbsolutePath))
            return (null, $"That link is to a single file. {Help}");

        var id = FolderPath().Match(link.AbsolutePath) is { Success: true } folder ? folder.Groups[1].Value
            : IdPath().IsMatch(link.AbsolutePath) ? QueryId(link.Query)
            : null;
        return id is not null && IsId(id) ? (id, null) : (null, $"There's no folder in that link. {Help}");
    }

    private static string? QueryId(string query) =>
        query.TrimStart('?').Split('&').FirstOrDefault(p => p.StartsWith("id=", StringComparison.Ordinal))?[3..];

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{10,200}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A/drive/(?:mobile/)?(?:u/[0-9]+/)?folders/([^/]+)/?\z")]
    private static partial Regex FolderPath();

    [GeneratedRegex(@"\A/file/")]
    private static partial Regex FilePath();

    [GeneratedRegex(@"\A/(?:u/[0-9]+/)?(?:open|folderview|embeddedfolderview)/?\z")]
    private static partial Regex IdPath();
}

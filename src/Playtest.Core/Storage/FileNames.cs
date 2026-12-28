namespace Playtest.Core.Storage;

public static class FileNames
{
    private const int MaxLength = 80;

    // Windows refuses these wherever the app runs, so the same name works on every computer.
    private const string NotAllowed = "<>:\"/\\|?*";

    private static readonly string[] Reserved =
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })];

    /// <summary>Turns any text, such as a project name, into a safe file name without an extension.</summary>
    public static string Clean(string text, string ifEmpty = "Playtest cards")
    {
        var name = string.Concat(text.Select(c => NotAllowed.Contains(c) || char.IsControl(c) ? ' ' : c));
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > MaxLength) name = name[..MaxLength];
        name = name.Trim(' ', '.');
        if (name.Length == 0) return ifEmpty;
        return Reserved.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase) ? "_" + name : name;
    }
}

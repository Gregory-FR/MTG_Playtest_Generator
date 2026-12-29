using System.Text.RegularExpressions;

namespace Playtest.UI.Tests;

/// <summary>
/// Whether every script and stylesheet the source names is really served. The other tests here pretend to be the browser,
/// so a wrong address would pass them and only be noticed on screen.
/// </summary>
public sealed partial class AssetTests
{
    private static readonly Uri Root = new("http://app/");
    internal static readonly string Repository = FindRepository();
    private static readonly Dictionary<string, string> Files = new[] { "src", "tools" }.Select(f => Path.Combine(Repository, f)).Where(Directory.Exists)
        .SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories)).Select(f => Path.GetRelativePath(Repository, f).Replace('\\', '/'))
        .Where(f => !OutputFolder().IsMatch(f) && Path.GetExtension(f) is ".razor" or ".cs" or ".html" or ".js" or ".css" or ".csproj")
        .ToDictionary(f => f, f => File.ReadAllText(Path.Combine(Repository, f)));
    private static readonly Project[] Projects = [.. Files.Keys.Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)).Select(f => new Project(f))];

    private static readonly string[] Pages = [.. Files.Where(f => f.Value.Contains("<!DOCTYPE html>", StringComparison.OrdinalIgnoreCase)).Select(f => f.Key)];

    /// <summary>Address to file. Isolated styles have no file: one address stands for all of them.</summary>
    private static readonly Dictionary<Uri, string> Served = Files.Keys.Where(f => f.EndsWith(".js", StringComparison.Ordinal) || f.EndsWith(".css", StringComparison.Ordinal))
        .Select(f => (Address: AddressOf(f), File: f)).Where(s => s.Address is not null).ToDictionary(s => s.Address!, s => s.File);

    private static readonly bool HasIsolatedStyles = Files.Keys.Any(f => f.EndsWith(".razor.css", StringComparison.Ordinal));

    private sealed record Project(string File)
    {
        public string Folder { get; } = File[..(File.LastIndexOf('/') + 1)];
        public bool IsApp => Pages.Any(p => p.StartsWith(Folder, StringComparison.Ordinal));
        public Uri Address => IsApp ? Root : new Uri(Root, $"_content/{Path.GetFileNameWithoutExtension(File)}/");
        public Uri IsolatedStyles => new(Root, $"{(AssemblyName().Match(Files[File]) is { Success: true } m ? m.Groups[1].Value : Path.GetFileNameWithoutExtension(File))}.styles.css");
    }

    [Fact]
    public void Every_script_and_stylesheet_that_is_named_exists()
    {
        None(Files.Keys.SelectMany(f => NamedIn(f).Where(a => !IsServed(f, a)).Select(a => $"{f} names {a.AbsolutePath}")));
    }

    [Fact]
    public void Every_script_is_used()
    {
        var used = Files.Keys.SelectMany(NamedIn).ToHashSet();
        Assert.NotEmpty(Served);
        None(Served.Where(s => s.Value.EndsWith(".js", StringComparison.Ordinal) && !used.Contains(s.Key)).Select(s => $"nothing names {s.Value}"));
    }

    [Fact]
    public void Every_app_loads_every_stylesheet()
    {
        Assert.Equal(2, Pages.Length); // in the browser and in a window of its own
        foreach (var page in Pages)
        {
            var needed = Served.Where(s => s.Value.EndsWith(".css", StringComparison.Ordinal)).Select(s => s.Key);
            if (HasIsolatedStyles) needed = needed.Append(ProjectOf(page).IsolatedStyles);
            None(needed.Except(NamedIn(page)).Select(a => $"{page} lacks {a.AbsolutePath}"));
        }
    }

    private static void None(IEnumerable<string> problems) => Assert.True(!problems.Any(), string.Join('\n', problems));

    private static Project ProjectOf(string file) => Projects.Single(p => file.StartsWith(p.Folder, StringComparison.Ordinal));

    /// <summary>Null for files that aren't served by themselves.</summary>
    private static Uri? AddressOf(string file)
    {
        var project = ProjectOf(file);
        var path = file[project.Folder.Length..];
        return path.StartsWith("wwwroot/", StringComparison.Ordinal) ? new Uri(project.Address, path["wwwroot/".Length..])
            : path.EndsWith(".razor.js", StringComparison.Ordinal) ? new Uri(project.Address, path)
            : null;
    }

    private static IEnumerable<Uri> NamedIn(string file)
    {
        // Scripts and styles name others from where they are themselves. Everything else does so from the page.
        var from = Path.GetExtension(file) is ".js" or ".css" ? AddressOf(file) ?? ProjectOf(file).Address : Root;
        return Name().Matches(Files[file]).Select(m => new Uri(from, m.Groups[1].Value)).Where(a => a.Host == Root.Host && !a.AbsolutePath.StartsWith("/_framework/", StringComparison.Ordinal));
    }

    private static bool IsServed(string file, Uri address) => Served.ContainsKey(address) || (HasIsolatedStyles && address == ProjectOf(file).IsolatedStyles);

    private static string FindRepository()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "PlaytestGenerator.slnx")))
            folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException("The tests aren't inside the repository.");
        return folder;
    }

    [GeneratedRegex("""["'(]([^"'()\s]+\.(?:js|css))["')]""")]
    private static partial Regex Name();

    [GeneratedRegex("/(?:bin|obj)/")]
    private static partial Regex OutputFolder();

    [GeneratedRegex("<AssemblyName>(.+?)</AssemblyName>")]
    private static partial Regex AssemblyName();
}

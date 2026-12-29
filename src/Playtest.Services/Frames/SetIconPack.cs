using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Playtest.Core.Cards;
using Playtest.Rendering.Creator.Real;
using Playtest.Services.Scryfall;
using Playtest.Services.Storage;
using Playtest.Services.Web;

namespace Playtest.Services.Frames;

/// <summary>
/// The frame pack, and on top of it Scryfall's plain symbols for the sets it hasn't got, new ones included.
/// These can't be checked by hand beforehand, so they are never handed to anything but our own reader,
/// which knows plain shapes and refuses a file with anything else in it.
/// </summary>
/// <param name="web">May contact only <see cref="Host"/>.</param>
public sealed partial class SetIconPack(IFramePack frames, AllowedHttp web, string dataFolder) : IFramePack, IDisposable
{
    public const string Host = "svgs.scryfall.io";

    private const string Prefix = "set-icons/";
    private const int MaxBytes = 500_000;

    private readonly string _folder = Path.Combine(dataFolder, "frames", "set-icons");
    private readonly ConcurrentDictionary<string, Task<bool>> _fetches = new();

    public IReadOnlySet<string> Names => frames.Names;

    // Scryfall's "default" only means that it has no symbol.
    public string? IconFor(string set) => SetName().IsMatch(set) && set != "default" ? $"{Prefix}{set}.svg" : null;

    public async Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default)
    {
        var icons = names.Where(IsIcon).ToArray();
        await frames.FetchAsync(icons.Length == 0 ? names : [.. names.Except(icons)], cancel);
        foreach (var icon in icons)
        {
            // Shared by all the cards that want it. A lost connection is worth another try later.
            if (!await _fetches.GetOrAdd(icon, FetchIconAsync).WaitAsync(cancel))
                _fetches.TryRemove(icon, out _);
        }
    }

    public byte[] Read(string name) => IsIcon(name) ? File.ReadAllBytes(PathFor(name)) : frames.Read(name);

    /// <returns>False if it is worth asking again.</returns>
    private async Task<bool> FetchIconAsync(string name)
    {
        var path = PathFor(name);
        if (File.Exists(path)) return true;
        try
        {
            using var response = await web.GetAsync(new Uri($"https://{Host}/sets/{Path.GetFileName(path)}"));
            if (response.StatusCode == HttpStatusCode.NotFound) return true;
            if (await WebBody.ReadAsync(response, "Scryfall", MaxBytes, CancellationToken.None) is { } file)
                await WholeFile.WriteAsync(path, file, CancellationToken.None);
            return true;
        }
        catch (Exception e) when (e is OutsideServiceException or IOException or UnauthorizedAccessException)
        {
            return false; // the card is drawn without its symbol
        }
    }

    private static bool IsIcon(string name) => name.StartsWith(Prefix, StringComparison.Ordinal);

    private string PathFor(string name) => SetName().IsMatch(Path.GetFileNameWithoutExtension(name))
        ? Path.Combine(_folder, Path.GetFileNameWithoutExtension(name) + ".svg")
        : throw new ArgumentException("That isn't a set.", nameof(name));

    [GeneratedRegex(@"\A[a-z0-9]{2,16}\z")]
    private static partial Regex SetName();

    public void Dispose()
    {
        (frames as IDisposable)?.Dispose();
        web.Dispose();
    }
}

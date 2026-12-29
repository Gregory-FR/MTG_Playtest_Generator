using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Net;
using System.Security.Cryptography;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Rendering.Creator.Real;
using Playtest.Services.Scryfall;
using Playtest.Services.Storage;
using Playtest.Services.Web;

namespace Playtest.Services.Frames;

/// <summary>
/// Downloads real frame pictures, fonts and symbols from a public collection, the first time each is needed.
/// Every file was checked by hand beforehand and is listed with its SHA-256 in FramePack.txt. Anything that
/// isn't exactly that file is thrown away unopened, and pictures are redrawn by our own checker as well.
/// </summary>
public sealed class FramePack : IFramePack, IDisposable
{
    public const string Host = "raw.githubusercontent.com";

    // One fixed version, so later changes to the collection can't reach the app.
    private const string Source = $"https://{Host}/Investigamer/cardconjurer/2fcddba8966156d484cedf54d8214996748dd5e1/";
    private const int AtOnce = 4;

    internal sealed record Entry(string Sha256, int Bytes);

    private readonly AllowedHttp _web;
    private readonly IImageSanitizer _sanitizer;
    private readonly string _folder;
    private readonly FrozenDictionary<string, Entry> _files;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly SemaphoreSlim _downloads = new(AtOnce);

    /// <param name="web">May contact only <see cref="Host"/>.</param>
    public FramePack(AllowedHttp web, IImageSanitizer sanitizer, string dataFolder) : this(web, sanitizer, dataFolder, ReadList())
    {
    }

    internal FramePack(AllowedHttp web, IImageSanitizer sanitizer, string dataFolder, IReadOnlyDictionary<string, Entry> files)
    {
        (_web, _sanitizer, _folder) = (web, sanitizer, Path.Combine(dataFolder, "frames"));
        _files = files.ToFrozenDictionary();
        Names = _files.Keys.ToFrozenSet();
    }

    public IReadOnlySet<string> Names { get; }

    public Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default) => Task.WhenAll(names.Select(n => FetchAsync(n, cancel)));

    public byte[] Read(string name)
    {
        var file = File.ReadAllBytes(PathFor(name));
        // Pictures were redrawn by the checker. Fonts and symbols are kept as they came, so make sure they still are.
        if (!IsPicture(name) && !IsExactly(file, _files[name]))
            throw new InvalidDataException("A file in the frame pack has been changed.");
        return file;
    }

    private async Task FetchAsync(string name, CancellationToken cancel)
    {
        var path = PathFor(name);
        if (File.Exists(path)) return;
        var gate = _gates.GetOrAdd(name, _ => new SemaphoreSlim(1));
        await gate.WaitAsync(cancel);
        try
        {
            if (File.Exists(path)) return;
            await _downloads.WaitAsync(cancel);
            try
            {
                var file = await DownloadAsync(name, cancel);
                if (IsPicture(name))
                    file = (await _sanitizer.SanitizeAsync(new MemoryStream(file), cancel)).Png;
                await WholeFile.WriteAsync(path, file, cancel);
            }
            finally
            {
                _downloads.Release();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<byte[]> DownloadAsync(string name, CancellationToken cancel)
    {
        var entry = _files[name];
        using var response = await _web.GetAsync(new Uri(Source + name), cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new OutsideServiceException("The real frames aren't available online any more.");
        var file = await WebBody.ReadAsync(response, "The frame collection", entry.Bytes, cancel);
        return file is not null && IsExactly(file, entry)
            ? file : throw new OutsideServiceException("A frame file isn't the one that was safety-checked, so it was thrown away.") { WasBlocked = true };
    }

    private static bool IsExactly(byte[] file, Entry entry) => file.Length == entry.Bytes && Convert.ToHexStringLower(SHA256.HashData(file)) == entry.Sha256;

    private static bool IsPicture(string name) => name.EndsWith(".png", StringComparison.Ordinal);

    // Named by fingerprint, so a file name never comes from outside.
    private string PathFor(string name) => _files.TryGetValue(name, out var entry)
        ? Path.Combine(_folder, entry.Sha256 + Path.GetExtension(name))
        : throw new ArgumentException("That file isn't in the frame pack.", nameof(name));

    internal static Dictionary<string, Entry> ReadList()
    {
        using var list = new StreamReader(typeof(FramePack).Assembly.GetManifestResourceStream("FramePack.txt")!);
        return list.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', 3))
            .ToDictionary(p => p[2], p => new Entry(p[0], int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture)));
    }

    public void Dispose() => _web.Dispose();
}

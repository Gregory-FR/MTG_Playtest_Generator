using System.Collections.Frozen;
using System.Net;
using System.Security.Cryptography;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Rendering.Creator.Real;
using Playtest.Services.Storage;
using Playtest.Services.Http;

namespace Playtest.Services.Frames;

/// <summary>
/// Fetches real frames, fonts and symbols when first needed. Each was checked by hand and is listed with its SHA-256
/// in FramePack.txt. Anything else is thrown away unopened, and pictures are also redrawn by the image worker.
/// </summary>
public sealed class FramePack : IFramePack
{
    public const string Host = "raw.githubusercontent.com";

    // A fixed version, so later changes can't reach the app.
    private const string Source = $"https://{Host}/Investigamer/cardconjurer/2fcddba8966156d484cedf54d8214996748dd5e1/";
    private const int AtOnce = 4;

    internal sealed record Entry(string Sha256, int Bytes);

    private readonly AllowedHttp _web;
    private readonly IImageSanitizer _sanitizer;
    private readonly string _folder;
    private readonly FrozenDictionary<string, Entry> _files;
    private readonly SharedWork<string, string> _downloads = new(AtOnce);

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
        // Pictures were redrawn, so they don't match the list. The rest is kept as it came, so check it again.
        if (!IsPicture(name) && !IsExactly(file, _files[name]))
            throw new InvalidDataException("A file in the frame pack has been changed.");
        return file;
    }

    private async Task FetchAsync(string name, CancellationToken cancel)
    {
        var path = PathFor(name);
        if (File.Exists(path)) return;
        await _downloads.RunAsync(path, async stop =>
        {
            if (File.Exists(path)) return path; // another run may have just finished it
            var file = await DownloadAsync(name, stop);
            if (IsPicture(name))
                file = (await _sanitizer.SanitizeAsync(new MemoryStream(file), stop)).Png;
            await WholeFile.WriteAsync(path, file, stop);
            return path;
        }, cancel);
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

    // By fingerprint, so a file name never comes from outside.
    private string PathFor(string name) => _files.TryGetValue(name, out var entry)
        ? Path.Combine(_folder, entry.Sha256 + Path.GetExtension(name))
        : throw new ArgumentException("That file isn't in the frame pack.", nameof(name));

    internal static Dictionary<string, Entry> ReadList()
    {
        using var list = new StreamReader(typeof(FramePack).Assembly.GetManifestResourceStream("FramePack.txt")!);
        return list.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', 3))
            .ToDictionary(p => p[2], p => new Entry(p[0], int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture)));
    }
}

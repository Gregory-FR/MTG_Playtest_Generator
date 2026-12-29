using System.Collections.Concurrent;
using System.Text;
using Playtest.Rendering.Creator.Real;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

/// <summary>Stands in for the downloaded frames: plain pictures, one symbol shape and this PC's own font.</summary>
internal sealed class FakeFramePack(IReadOnlySet<string>? names = null, string? icon = null) : IFramePack
{
    private readonly ConcurrentDictionary<string, bool> _fetched = new();

    /// <summary>Has everything, unless told otherwise.</summary>
    public IReadOnlySet<string> Names { get; } = names ?? new Everything();
    public ICollection<string> Fetched => _fetched.Keys;

    public string? IconFor(string set) => icon is null ? null : $"icons/{set}.svg";

    public Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default)
    {
        foreach (var name in names)
            _fetched[name] = true;
        return Task.CompletedTask;
    }

    public byte[] Read(string name)
    {
        if (!_fetched.ContainsKey(name))
            throw name.StartsWith("icons/", StringComparison.Ordinal) ? new DirectoryNotFoundException() : // as on a new PC
                new InvalidOperationException($"{name} was used without being fetched first.");
        if (name.StartsWith("icons/", StringComparison.Ordinal))
            return icon!.Length > 0 ? Encoding.UTF8.GetBytes(icon) : throw new FileNotFoundException();
        if (name.EndsWith(".svg", StringComparison.Ordinal))
            return Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg" width="600" height="600"><circle cx="300" cy="300" r="300" fill="#ff00ff"/></svg>""");
        if (name.StartsWith("fonts/", StringComparison.Ordinal))
        {
            using var font = SKTypeface.Default.OpenStream(out _);
            var bytes = new byte[font.Length];
            font.Read(bytes, bytes.Length);
            return bytes;
        }
        using var bitmap = new SKBitmap(63, 88);
        bitmap.Erase(Colour(name));
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>A half-clear colour that depends on the name.</summary>
    public static SKColor Colour(string name) => Path.GetFileNameWithoutExtension(name) switch
    {
        "u" or "lu" => new(0, 0, 255),
        "r" or "lr" => new(255, 0, 0),
        "m" => new(255, 215, 0),
        "l" => new(120, 80, 40),
        "a" => new(150, 150, 150),
        "pinline" or "rules" or "frame" => SKColors.Black,
        _ => new(200, 200, 200, 128),
    };

    private sealed class Everything : HashSet<string>, IReadOnlySet<string>
    {
        bool IReadOnlySet<string>.Contains(string item) => true;
    }
}

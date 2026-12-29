using SkiaSharp;

namespace Playtest.Rendering.Creator.Real;

/// <summary>Opens files from the frame pack and keeps the recent ones ready to draw.</summary>
internal sealed class FrameParts(IFramePack pack)
{
    // A frame is about 23 MB once open, and one card can need six of them.
    private const long MaxOpenBytes = 250_000_000;

    private static readonly Dictionary<string, TextRole> Fonts = new()
    {
        ["fonts/beleren-b.ttf"] = TextRole.Beleren,
        ["fonts/beleren-bsc.ttf"] = TextRole.BelerenCaps,
        ["fonts/mplantin.ttf"] = TextRole.Plantin,
        ["fonts/mplantin-i.ttf"] = TextRole.PlantinItalic,
        ["fonts/matrix-b.ttf"] = TextRole.Matrix,
        ["fonts/goudy-medieval.ttf"] = TextRole.Medieval,
        ["fonts/gotham-medium.ttf"] = TextRole.Gotham,
        ["fonts/SpecialElite-Regular.ttf"] = TextRole.Typewriter,
        ["fonts/Gill Sans Medium.otf"] = TextRole.GillSans,
    };

    private readonly Dictionary<string, SKImage> _open = [];
    private readonly List<string> _recent = [];
    private long _openBytes;

    internal static IEnumerable<string> FontNames => Fonts.Keys;
    internal SetSymbols Sets => field ??= new SetSymbols(pack, this);
    internal SymbolSheet Symbols => field ??= new SymbolSheet(pack);

    internal bool Has(string name) => pack.Names.Contains(name);

    public async Task PrepareAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default)
    {
        await pack.FetchAsync(names, cancel);
        foreach (var name in names)
        {
            if (Fonts.TryGetValue(name, out var role))
                CardFonts.Supply(role, () => OpenFont(name));
        }
    }

    internal SKImage Picture(string name)
    {
        lock (_open)
        {
            _recent.Remove(name);
            _recent.Add(name);
            if (_open.TryGetValue(name, out var ready)) return ready;

            using var data = SKData.CreateCopy(pack.Read(name));
            using var packed = SKImage.FromEncodedData(data) ?? throw new InvalidDataException("A frame picture can't be read.");
            var image = packed.ToRasterImage(ensurePixelData: true);
            _openBytes += image.Info.BytesSize64;
            while (_openBytes > MaxOpenBytes && _recent.Count > 1)
            {
                // Another card may still be drawing with it, so it is left for the garbage collector.
                if (_open.Remove(_recent[0], out var old))
                    _openBytes -= old.Info.BytesSize64;
                _recent.RemoveAt(0);
            }
            return _open[name] = image;
        }
    }

    private SKTypeface OpenFont(string name)
    {
        using var data = SKData.CreateCopy(pack.Read(name));
        return SKTypeface.FromData(data) ?? throw new InvalidDataException("A card font can't be read.");
    }
}

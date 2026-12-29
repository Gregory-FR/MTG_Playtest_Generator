using System.Collections.Concurrent;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.UI.Shared;

namespace Playtest.UI.State;

/// <summary>Screen-sized card pictures, drawn by the same code as the print and remembered while the app is open.</summary>
public sealed class CardPictures(ICardRenderer renderer)
{
    private const double ScreenDpi = 150;
    private const int MaxRemembered = 600;

    private readonly ConcurrentDictionary<(ArtRef, CardFormat, double), string?> _pictures = new();

    /// <summary>A picture asked for earlier is ready.</summary>
    public event Action? Changed;

    /// <summary>An address an image tag can show, or null while it is being drawn.</summary>
    public string? For(ArtRef art, string name, CardFormat card, double bleedMm)
    {
        var key = (art, card, bleedMm);
        if (_pictures.TryGetValue(key, out var ready))
            return ready;
        if (_pictures.Count >= MaxRemembered)
            _pictures.Clear();
        if (_pictures.TryAdd(key, null))
            _ = DrawAsync(key, name);
        return _pictures.GetValueOrDefault(key);
    }

    private async Task DrawAsync((ArtRef Art, CardFormat Card, double Bleed) key, string name)
    {
        try
        {
            var png = await renderer.RenderAsync(key.Art, name, key.Card, key.Bleed, ScreenDpi);
            _pictures[key] = Text.ImageAddress(png);
            Changed?.Invoke();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Leaves the named placeholder on the card.
        }
    }
}

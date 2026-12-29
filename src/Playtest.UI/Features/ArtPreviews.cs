using System.Collections.Concurrent;
using Playtest.Core.Cards;
using Playtest.Core.Projects;

namespace Playtest.UI.Features;

/// <summary>Gets small pictures of art for the screen, and remembers them while the app is open.</summary>
public sealed class ArtPreviews(IEnumerable<IArtFinder> finders)
{
    private readonly ConcurrentDictionary<(ArtKind, string), ArtRef> _ready = new();
    private readonly HashSet<string> _deleted = [];

    /// <summary>The same art with whatever images are already here.</summary>
    public ArtRef Known(ArtRef art)
    {
        lock (_deleted) art = art.WithoutImages(_deleted);
        return art.LibraryKey is null && _ready.TryGetValue((art.Kind, art.Key), out var ready)
            ? art with { PreviewKey = art.PreviewKey ?? ready.PreviewKey, LibraryKey = ready.LibraryKey }
            : art;
    }

    /// <summary>All art whose small picture was fetched while the app was open.</summary>
    public IEnumerable<ArtRef> Fetched => _ready.Values;

    /// <summary>These images are gone from the library, so they are fetched again if they are wanted again.</summary>
    public void Forget(IReadOnlySet<string> keys)
    {
        lock (_deleted) _deleted.UnionWith(keys);
        foreach (var (art, ready) in _ready)
            if (ready.PreviewKey is { } key && keys.Contains(key)) _ready.TryRemove(art, out _);
    }

    public static bool HasPicture(ArtRef art) => art.IsReadyToPrint || art.PreviewKey is not null;

    /// <returns>The art with a picture, or why there isn't one.</returns>
    public async Task<(ArtRef Art, string? Problem)> GetAsync(ArtRef art, CancellationToken cancel)
    {
        art = Known(art);
        if (HasPicture(art)) return (art, null);
        if (finders.FirstOrDefault(f => f.Handles(art)) is not { } finder)
            return (art, "There's no picture of this art.");
        try
        {
            var ready = await finder.FetchPreviewAsync(art, cancel);
            // The same picture has the same key each time, so it counts as here again.
            lock (_deleted) _deleted.ExceptWith(new[] { ready.PreviewKey, ready.LibraryKey }.OfType<string>());
            _ready[(art.Kind, art.Key)] = ready;
            return (ready, null);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return (art, ArtProblem.Describe(e));
        }
    }
}

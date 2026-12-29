using System.Collections.Concurrent;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Projects;

namespace Playtest.UI.Features.Art;

public sealed class ArtPreviews(IEnumerable<IArtFinder> finders, IImageLibrary library)
{
    private readonly ConcurrentDictionary<(ArtKind, string), ArtRef> _ready = new();

    /// <summary>The same art, with the images that are here now.</summary>
    public ArtRef Known(ArtRef art)
    {
        if (!art.CanBeFetchedAgain) return art;
        var ready = _ready.GetValueOrDefault(art.Id);
        return art with { LibraryKey = Here(art.LibraryKey) ?? Here(ready?.LibraryKey), PreviewKey = Here(art.PreviewKey) ?? Here(ready?.PreviewKey) };

        string? Here(string? key) => key is not null && library.Contains(key) ? key : null;
    }

    public IEnumerable<ArtRef> Fetched => _ready.Values;

    public void Forget(IReadOnlySet<string> keys)
    {
        foreach (var (art, ready) in _ready)
            if (ready.PreviewKey is { } key && keys.Contains(key)) _ready.TryRemove(art, out _);
    }

    public static bool HasPicture(ArtRef art) => art.IsReadyToPrint || art.PreviewKey is not null;

    /// <summary>Problem says why the art has no picture.</summary>
    public async Task<(ArtRef Art, string? Problem)> GetAsync(ArtRef art, CancellationToken cancel)
    {
        art = Known(art);
        if (HasPicture(art)) return (art, null);
        if (finders.FirstOrDefault(f => f.Handles(art)) is not { } finder)
            return (art, "There's no picture of this art.");
        try
        {
            var ready = await finder.FetchPreviewAsync(art, cancel);
            _ready[art.Id] = ready;
            return (ready, null);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return (art, ArtProblem.Describe(e));
        }
    }
}

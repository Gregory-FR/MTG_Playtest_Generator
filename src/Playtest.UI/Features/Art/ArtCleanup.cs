using System.Text.RegularExpressions;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.UI.State;

namespace Playtest.UI.Features.Art;

/// <summary>Only deletes pictures the app can fetch again, once no card, saved project, card made here or card back uses them.</summary>
public sealed partial class ArtCleanup : IDisposable
{
    // Long enough to flick on and back without fetching twice.
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly Workspace _workspace;
    private readonly IProjectStore _projects;
    private readonly IImageLibrary _library;
    private readonly ArtPreviews _previews;
    private readonly ICustomCardStore _made;
    private readonly IDownloadedImages? _downloaded;
    private readonly TimeProvider _time;

    // Images still used elsewhere stay here until they aren't.
    private readonly HashSet<string> _replaced = [];
    private Project _before;
    private bool _wasUnsaved;
    private CancellationTokenSource? _waiting;

    public ArtCleanup(Workspace workspace, IProjectStore projects, IImageLibrary library, ArtPreviews previews, ICustomCardStore made,
        IDownloadedImages? downloaded = null, TimeProvider? time = null)
    {
        (_workspace, _projects, _library, _previews, _made, _time) = (workspace, projects, library, previews, made, time ?? TimeProvider.System);
        _downloaded = downloaded;
        (_before, _wasUnsaved) = (workspace.Project, workspace.HasUnsavedChanges);
        workspace.Changed += OnChanged;
    }

    // What was looked at is kept until this is over, as the person may go back to it.
    public bool IsChoosing
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (!value) _ = CleanSoonAsync();
        }
    }

    // Nothing is deleted meanwhile, as the card may use any picture and isn't saved yet.
    public bool IsMaking
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (!value) _ = CleanSoonAsync();
        }
    }

    /// <summary>Call it once unsaved work from the last time is back, as that may use what was left behind.</summary>
    public async Task StartAsync()
    {
        if (_downloaded is null || await Task.Run(_downloaded.TakeFromBefore) is not { Count: > 0 } before) return;
        _replaced.UnionWith(before);
        _ = CleanSoonAsync();
    }

    public async Task CleanAsync()
    {
        if (IsMaking || (_replaced.Count == 0 && !OnlyLookedAt().Any())) return;
        HashSet<string> saved;
        try
        {
            saved = await UsedBySavedFilesAsync();
        }
        catch (Exception e) when (e is SavedFileException or IOException or UnauthorizedAccessException)
        {
            return; // a file that can't be read may use any of them
        }

        // Nothing waits from here until the pictures are deleted, so the open project can't change meanwhile.
        if (IsMaking) return;
        _replaced.UnionWith(OnlyLookedAt());
        _replaced.RemoveWhere(k => !_library.Contains(k)); // a shared project can name anything
        saved.UnionWith(_workspace.Settings.UploadedBacks.Append(_workspace.Settings.DefaultBack).SelectMany(ImagesOf));
        saved.UnionWith(ImagesIn(_workspace.Project));
        // Undo can fetch most art again, but not the person's own pictures.
        saved.UnionWith(_workspace.OtherSteps.SelectMany(ArtIn).Distinct().SelectMany(a => a.CanBeFetchedAgain ? OwnPictures(a) : ImagesOf(a)));

        var deleted = _replaced.Where(k => !saved.Contains(k) && _library.Remove(k)).ToHashSet();
        if (deleted.Count == 0) return;
        _replaced.ExceptWith(deleted);
        _previews.Forget(deleted);
        await _workspace.ForgetImagesAsync(deleted);
    }

    public void Dispose()
    {
        _workspace.Changed -= OnChanged;
        _waiting?.Cancel();
    }

    private IEnumerable<string> OnlyLookedAt()
    {
        if (IsChoosing) return [];
        // By art, as a card's own picture may have arrived without being noted on the card yet.
        var chosen = ArtIn(_workspace.Project).Select(a => a.Id).ToHashSet();
        return _previews.Fetched.Where(a => a.CanBeFetchedAgain && !chosen.Contains(a.Id)).Select(a => a.PreviewKey).OfType<string>();
    }

    private void OnChanged()
    {
        var (before, now, wasUnsaved) = (_before, _workspace.Project, _wasUnsaved);
        (_before, _wasUnsaved) = (now, _workspace.HasUnsavedChanges);
        if (ReferenceEquals(before, now) && wasUnsaved == _wasUnsaved) return;

        if (before.Id == now.Id && !ReferenceEquals(before, now))
        {
            var cards = now.Cards.DistinctBy(c => c.Id).ToDictionary(c => c.Id);
            foreach (var old in before.Cards)
                if (cards.TryGetValue(old.Id, out var card) && old.Art is { CanBeFetchedAgain: true } art && !art.IsSameArt(card.Art))
                    _replaced.UnionWith(art.Images);
        }
        if (_replaced.Count > 0) _ = CleanSoonAsync();
    }

    private async Task CleanSoonAsync()
    {
        _waiting?.Cancel();
        var waiting = _waiting = new CancellationTokenSource();
        try
        {
            await Task.Delay(Wait, _time, waiting.Token);
            await CleanAsync();
        }
        catch (OperationCanceledException) { } // changed again
    }

    private async Task<HashSet<string>> UsedBySavedFilesAsync()
    {
        var used = new HashSet<string>();
        foreach (var file in await _projects.ListAsync())
            used.UnionWith(ImagesIn(await _projects.LoadAsync(file.Id)));
        if (await _projects.LoadRecoveryAsync() is { } unsaved)
            used.UnionWith(ImagesIn(unsaved));
        foreach (var file in await _made.ListAsync())
        {
            var card = await _made.LoadAsync(file.Id);
            used.UnionWith(new[] { card.Front.ArtKey, card.Back?.ArtKey }.OfType<string>());
        }
        return used;
    }

    private static IEnumerable<ArtRef> ArtIn(Project project) =>
        project.Cards.SelectMany(c => new[] { c.Art, c.Back }).Append(project.Back).OfType<ArtRef>().Distinct();

    private static IEnumerable<string> ImagesIn(Project project) => ArtIn(project).SelectMany(ImagesOf);

    private static IEnumerable<string> ImagesOf(ArtRef art) => art.Images.Concat(OwnPictures(art));

    // A real frame around someone's own picture names that picture in its key.
    private static IEnumerable<string> OwnPictures(ArtRef art) => ImageKey().Matches(art.Key).Select(m => m.Value);

    [GeneratedRegex("[0-9a-f]{64}")]
    private static partial Regex ImageKey();
}

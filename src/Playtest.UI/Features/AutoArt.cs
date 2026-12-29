using Playtest.Core.Cards;
using Playtest.Core.Projects;

namespace Playtest.UI.Features;

/// <summary>Gives new cards some art straight away, so only the ones someone cares about need choosing by hand.</summary>
public sealed class AutoArt(Workspace workspace, IEnumerable<IArtFinder> finders, ArtPreviews previews) : IDisposable
{
    // In the same order as the art popup, so a card starts with what the popup counts as 1.
    private readonly IArtFinder[] _finders = [.. finders.OrderBy(f => f.Order)];
    private readonly HashSet<string> _nothingFor = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _closing = new();
    private bool _hideNotFound;

    public event Action? Changed;

    public bool IsRunning { get; private set; }

    /// <summary>Why it stopped early, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Cards that were looked up everywhere without finding any art, until someone dismisses it.</summary>
    public IReadOnlyList<string> NotFound => _hideNotFound ? [] : [.. workspace.Project.Cards
        .Where(c => c.Art is null && _nothingFor.Contains(c.Name)).Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Different cards still waiting for art.</summary>
    public int Waiting => Names().Count();

    /// <summary>Finds art for every card that has none. Art chosen meanwhile is never replaced.</summary>
    public async Task RunAsync()
    {
        if (IsRunning || _finders.Length == 0 || !Names().Any()) return;
        (IsRunning, Problem) = (true, null);
        Changed?.Invoke();
        var pictures = new List<Task>();
        try
        {
            while (Problem is null && Names().FirstOrDefault() is { } name)
            {
                if (await FindAsync(name) is not { } art) continue;
                await workspace.FillArtAsync(name, art);
                pictures.Add(ShowAsync(art));
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Problem = ArtProblem.Describe(e); // nobody waits for this task, so say it here or it is never seen
        }
        finally
        {
            // Before the pictures arrive, so cards added meanwhile get their own turn.
            IsRunning = false;
            Changed?.Invoke();
        }
        await Task.WhenAll(pictures);
    }

    public void DismissProblem()
    {
        Problem = null;
        Changed?.Invoke();
    }

    public void DismissNotFound()
    {
        _hideNotFound = true;
        Changed?.Invoke();
    }

    /// <summary>Looks again for cards that had no art, for example after adding a Drive.</summary>
    public Task TryAgainAsync()
    {
        _nothingFor.Clear();
        return RunAsync();
    }

    public void Dispose() => _closing.Cancel();

    private IEnumerable<string> Names() => workspace.Project.Cards
        .Where(c => c.Art is null && !_nothingFor.Contains(c.Name))
        .Select(c => c.Name)
        .Distinct(StringComparer.OrdinalIgnoreCase);

    private async Task<ArtRef?> FindAsync(string name)
    {
        string? problem = null;
        foreach (var finder in _finders)
        {
            try
            {
                if ((await finder.FindAsync(name, _closing.Token)).FirstOrDefault() is { } option)
                    return option.Art;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                problem ??= ArtProblem.Describe(e);
            }
        }

        // If something couldn't be reached, this card deserves another try later.
        if (problem is not null) Problem = problem;
        else
        {
            _nothingFor.Add(name);
            _hideNotFound = false;
        }
        return null;
    }

    private async Task ShowAsync(ArtRef art)
    {
        try
        {
            var (ready, _) = await previews.GetAsync(art, _closing.Token);
            if (ready.PreviewKey is not null)
                await workspace.KeepFetchedAsync(ready);
        }
        catch (OperationCanceledException) { }
    }
}

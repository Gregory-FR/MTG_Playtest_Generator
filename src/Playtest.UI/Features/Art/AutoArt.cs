using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.UI.State;

namespace Playtest.UI.Features.Art;

public sealed class AutoArt(Workspace workspace, IEnumerable<IArtFinder> finders, ArtPreviews previews, TimeProvider? time = null) : IDisposable
{
    // The first try of a day is the likeliest to fail.
    private static readonly TimeSpan[] TryAgainAfter = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4)];

    // The popup's order, so a card starts with what the popup counts as 1.
    private readonly IArtFinder[] _finders = [.. finders.OrderBy(f => f.Order)];
    private readonly HashSet<string> _nothingFor = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _closing = new();
    private readonly HashSet<(ArtKind, string)> _loading = [];
    private bool _hideNotFound;

    public event Action? Changed;

    public bool IsRunning { get; private set; }

    public string? Problem { get; private set; }

    public IReadOnlyList<string> NotFound => _hideNotFound ? [] : [.. workspace.Project.Cards
        .Where(c => c.Art is null && _nothingFor.Contains(c.Name)).Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase)];

    public int Waiting => Names().Count();

    /// <summary>Art chosen meanwhile is never replaced.</summary>
    public async Task RunAsync()
    {
        if (_finders.Length == 0) return;
        if (!IsRunning) Problem = null;
        var missing = ShowMissingAsync();
        await FillAsync();
        await missing;
    }

    /// <summary>For art that couldn't be reached last time, or that undo brought back after its picture was deleted.</summary>
    public Task ShowMissingAsync() => Task.WhenAll(workspace.Project.Cards.Select(c => c.Art).Append(workspace.Project.Back).OfType<ArtRef>()
        .Where(a => !ArtPreviews.HasPicture(a) && _finders.Any(f => f.Handles(a))).DistinctBy(a => a.Id).Select(ShowAsync).ToArray());

    private async Task FillAsync()
    {
        if (IsRunning || !Names().Any()) return;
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
            Problem = ArtProblem.Describe(e); // nobody waits for this task, so nothing else would show it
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
                // The next source isn't asked, or a card would keep other art because this one was briefly away.
                problem = ArtProblem.Describe(e);
                break;
            }
        }

        // After a problem, this card deserves another try later.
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
        if (!_loading.Add(art.Id)) return;
        try
        {
            for (var tries = 0; ; tries++)
            {
                var (ready, problem) = await previews.GetAsync(art, _closing.Token);
                if (problem is null)
                {
                    await workspace.KeepFetchedAsync(ready);
                    return;
                }
                if (tries == TryAgainAfter.Length)
                {
                    // Or the card would stay dark, and nobody could tell why.
                    Problem = problem;
                    Changed?.Invoke();
                    return;
                }
                await Task.Delay(TryAgainAfter[tries], time ?? TimeProvider.System, _closing.Token);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _loading.Remove(art.Id);
        }
    }
}

using Playtest.Core.Cards;
using Playtest.Core.Projects;
using Playtest.UI.State;

namespace Playtest.UI.Features.Art;

/// <summary>Fetches full-size art for the whole project, when asked. The project stays usable meanwhile.</summary>
public sealed class FullSizePull(Workspace workspace, IEnumerable<IArtFinder> finders)
{
    public sealed record Failure(string Cards, string Art, string Problem);

    private const int AtOnce = 4;
    private CancellationTokenSource? _stop;

    public event Action? Changed;

    public bool IsRunning => _stop is not null;
    public bool WasCancelled { get; private set; }
    public int Done { get; private set; }
    public int Total { get; private set; }
    public IReadOnlyList<Failure> Failures { get; private set; } = [];

    /// <summary>True from the first press until the person closes the result.</summary>
    public bool HasNews { get; private set; }

    /// <summary>How many cards still have art that is too small to print.</summary>
    public int CardsWaiting => workspace.Project.Cards.Count(c => Waiting(c.Art) || Waiting(c.Back));

    public bool IsNeeded => CardsWaiting > 0 || Waiting(workspace.Project.Back);

    public async Task RunAsync()
    {
        if (IsRunning) return;

        // The same art on four copies is one fetch.
        var project = workspace.Project;
        var wanted = project.Cards.SelectMany(c => new[] { (Art: c.Art, c.Name), (Art: c.Back, c.Name) })
            .Append((Art: project.Back, Name: "Card back"))
            .Where(use => Waiting(use.Art))
            .GroupBy(use => use.Art!.Id)
            .Select(g => (Art: g.First().Art!, Cards: string.Join(", ", g.Select(use => use.Name).Distinct(StringComparer.OrdinalIgnoreCase))))
            .ToArray();

        using var stop = _stop = new CancellationTokenSource();
        (Done, Total, Failures, WasCancelled, HasNews) = (0, wanted.Length, [], false, true);
        Changed?.Invoke();
        try
        {
            // Stays on the screen's own thread, so edits to the project never overlap.
            var room = new SemaphoreSlim(AtOnce, AtOnce);
            await Task.WhenAll(wanted.Select(async want =>
            {
                await room.WaitAsync(stop.Token);
                try { await PullAsync(want.Art, want.Cards, stop.Token); }
                finally { room.Release(); }
            }));
        }
        catch (OperationCanceledException)
        {
            WasCancelled = true;
        }
        finally
        {
            _stop = null;
            Changed?.Invoke();
        }
    }

    public void Cancel() => _stop?.Cancel();

    public void Close()
    {
        HasNews = false;
        Changed?.Invoke();
    }

    private async Task PullAsync(ArtRef art, string cards, CancellationToken cancel)
    {
        try
        {
            var finder = finders.FirstOrDefault(f => f.Handles(art))
                ?? throw new OutsideServiceException("The app doesn't know where this art came from. Choose the art again.");
            // Applied to the project as it is now, so edits made during the fetch are kept.
            await workspace.KeepFetchedAsync(await finder.PullFullSizeAsync(art, cancel));
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            Failures = [.. Failures, new Failure(cards, art.Label, ArtProblem.Describe(e))];
        }
        Done++;
        Changed?.Invoke();
    }

    private static bool Waiting(ArtRef? art) => art is { IsReadyToPrint: false };
}

using Playtest.Core.Cards;
using Playtest.Core.Projects;

namespace Playtest.UI.Features.Art;

/// <summary>Finders answer at their own speed, and one that fails never hides the others.</summary>
/// <param name="current">Stays in the list even if no finder knows it.</param>
public sealed class ArtSearch(IEnumerable<IArtFinder> finders, string cardName, ArtRef? current, Action changed) : IDisposable
{
    private readonly IArtFinder[] _finders = [.. finders.OrderBy(f => f.Order)];
    private readonly CancellationTokenSource _stop = new();
    private IReadOnlyList<ArtOption>[] _answers = [];

    public IReadOnlyList<ArtOption> Options { get; private set; } = [];
    public IReadOnlyList<string> Notices { get; private set; } = [];
    public ArtRef? Start => current;
    public bool IsBusy { get; private set; } = true;

    public async Task RunAsync()
    {
        _answers = [.. _finders.Select(_ => (IReadOnlyList<ArtOption>)[])];
        Update();
        await Task.WhenAll(_finders.Select(AskAsync));
        IsBusy = false;
        Update();
    }

    public int IndexOf(ArtRef? art)
    {
        for (var i = 0; art is not null && i < Options.Count; i++)
            if (Options[i].Art.IsSameArt(art)) return i;
        return -1;
    }

    private async Task AskAsync(IArtFinder finder, int place)
    {
        try
        {
            _answers[place] = await finder.FindAsync(cardName, current, _stop.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return;
        }
        catch (Exception e)
        {
            Notices = [.. Notices, ArtProblem.Describe(e)];
        }
        Update();
    }

    private void Update()
    {
        if (_stop.IsCancellationRequested) return;
        var all = _answers.SelectMany(a => a).DistinctBy(o => o.Art.Id).ToList();
        if (!IsBusy && current is not null && !all.Any(o => o.Art.IsSameArt(current)))
            all.Insert(0, new ArtOption(current, current.Label, "Already on this card"));
        Options = all;
        changed();
    }

    public void Dispose() => _stop.Cancel();
}

internal static class ArtProblem
{
    public static string Describe(Exception e) => e switch
    {
        OutsideServiceException or Core.Images.ImageRejectedException or SavedFileException => e.Message,
        // The PC's own reason, as a guess would send people looking in the wrong place.
        IOException or UnauthorizedAccessException => $"A file on this PC couldn't be opened or saved. {e.Message}",
        _ => "Something went wrong while getting this art. Try again.",
    };
}

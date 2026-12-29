using Playtest.Services.Http;

namespace Playtest.Services.Tests.Http;

public class SharedWorkTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_same_thing_is_fetched_once_for_everyone_who_asks()
    {
        var (work, runs, finish) = (new SharedWork<string, int>(4), 0, new TaskCompletionSource<int>());
        Task<int> Ask() => work.RunAsync("a", _ => { Interlocked.Increment(ref runs); return finish.Task; }, Cancel);
        var both = Task.WhenAll(Ask(), Ask());
        finish.SetResult(7);

        Assert.All(await both, result => Assert.Equal(7, result));
        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task One_person_giving_up_does_not_stop_it_for_the_others()
    {
        var (work, started, finish) = (new SharedWork<string, int>(4), new TaskCompletionSource(), new TaskCompletionSource());
        var wasStopped = false;
        async Task<int> Fetch(CancellationToken stop)
        {
            var end = finish.Task.WaitAsync(stop); // before saying so, or the test could be over before the waiting starts
            started.TrySetResult();
            try { await end; return 1; }
            catch (OperationCanceledException) { wasStopped = true; throw; }
        }
        using CancellationTokenSource first = new(), second = new();
        var (a, b) = (work.RunAsync("a", Fetch, first.Token), work.RunAsync("a", Fetch, second.Token));
        await started.Task;

        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.False(wasStopped);

        await second.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b);

        // Asking again starts afresh, once the stopped one has ended.
        finish.SetResult();
        Assert.Equal(1, await work.RunAsync("a", Fetch, Cancel));
        Assert.True(wasStopped);
    }

    [Fact]
    public async Task Only_four_run_at_once()
    {
        var (work, now, most) = (new SharedWork<int, int>(4), 0, 0);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => work.RunAsync(i, async _ =>
        {
            var running = Interlocked.Increment(ref now);
            lock (work) most = Math.Max(most, running);
            await Task.Delay(10, Cancel);
            return Interlocked.Decrement(ref now);
        }, Cancel)));
        Assert.InRange(most, 2, 4);
    }
}

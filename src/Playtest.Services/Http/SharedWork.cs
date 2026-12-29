namespace Playtest.Services.Http;

/// <summary>
/// Limits how much runs at once, and lets everyone who wants the same thing share one run of it.
/// The run is only cancelled once nobody is waiting for it any more.
/// </summary>
public sealed class SharedWork<TKey, T>(int atOnce) where TKey : notnull
{
    private sealed class Job
    {
        public CancellationTokenSource Stop { get; } = new();
        public Task<T> Task { get; set; } = null!;
        public int Waiting { get; set; }
    }

    private readonly SemaphoreSlim _room = new(atOnce, atOnce);
    private readonly Dictionary<TKey, Job> _jobs = [];

    public async Task<T> RunAsync(TKey key, Func<CancellationToken, Task<T>> work, CancellationToken cancel)
    {
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            Job? job;
            bool isStopping;
            lock (_jobs)
            {
                if (!_jobs.TryGetValue(key, out job))
                {
                    _jobs[key] = job = new Job();
                    var started = job;
                    job.Task = Task.Run(() => DoAsync(key, started, work), CancellationToken.None);
                }
                isStopping = job.Stop.IsCancellationRequested;
                if (!isStopping) job.Waiting++;
            }

            if (isStopping) // everyone else gave up on it, so wait for it to end and start afresh
            {
                await Task.WhenAny(job.Task.WaitAsync(cancel)); // never throws, however it ends
                continue;
            }

            try
            {
                return await job.Task.WaitAsync(cancel);
            }
            finally
            {
                lock (_jobs)
                {
                    if (--job.Waiting == 0 && !job.Task.IsCompleted)
                        job.Stop.Cancel();
                }
            }
        }
    }

    private async Task<T> DoAsync(TKey key, Job job, Func<CancellationToken, Task<T>> work)
    {
        try
        {
            await _room.WaitAsync(job.Stop.Token);
            try { return await work(job.Stop.Token); }
            finally { _room.Release(); }
        }
        finally
        {
            lock (_jobs) _jobs.Remove(key);
        }
    }
}

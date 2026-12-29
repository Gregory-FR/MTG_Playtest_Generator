using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Core.Settings;

namespace Playtest.UI.Tests;

internal sealed class FakeProjects : IProjectStore
{
    public Dictionary<Guid, Project> Saved { get; } = [];
    public HashSet<Guid> Damaged { get; } = [];
    public Project? Recovery { get; set; }
    public bool DiskIsFull { get; set; }
    public bool RecoveryIsDamaged { get; set; }

    /// <summary>When set, everything waits for this, as on a slow disk.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public async Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancel = default)
    {
        await Disk();
        return [.. Saved.Values.Select(p => new ProjectSummary(p.Id, p.Name, p.Cards.Count, DateTimeOffset.UnixEpoch))];
    }

    public async Task<Project> LoadAsync(Guid id, CancellationToken cancel = default)
    {
        await Disk();
        return Saved.TryGetValue(id, out var p) && !Damaged.Contains(id) ? p : throw new SavedFileException("Damaged.");
    }

    public async Task SaveAsync(Project project, CancellationToken cancel = default)
    {
        await Write();
        Saved[project.Id] = project;
        Recovery = null;
    }

    public async Task SaveCopyAsync(Project original, string name, CancellationToken cancel = default)
    {
        await Write();
        var copy = original.CopyAs(name);
        Saved[copy.Id] = copy;
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancel = default)
    {
        await Disk();
        Saved.Remove(id);
    }

    public async Task SaveRecoveryAsync(Project project, CancellationToken cancel = default)
    {
        await Write();
        Recovery = project;
    }

    public async Task<Project?> LoadRecoveryAsync(CancellationToken cancel = default)
    {
        await Disk();
        return RecoveryIsDamaged ? throw new SavedFileException("Damaged.") : Recovery;
    }

    public async Task DiscardRecoveryAsync(CancellationToken cancel = default)
    {
        await Disk();
        Recovery = null;
    }

    private Task Disk() => Hold?.Task ?? Task.CompletedTask;

    private async Task Write()
    {
        await Disk();
        if (DiskIsFull) throw new IOException("Disk full");
    }
}

/// <summary>A clock that stands still until a test moves it on.</summary>
internal sealed class StillClock : TimeProvider
{
    private readonly List<Timer> _waiting = [];
    private TimeSpan _now;

    public int Waiting { get { lock (_waiting) return _waiting.Count; } }

    public void Advance(TimeSpan by)
    {
        Timer[] due;
        lock (_waiting)
        {
            _now += by;
            due = [.. _waiting.Where(t => t.Due <= _now)];
            _waiting.RemoveAll(due.Contains);
        }
        foreach (var timer in due) timer.Ring();
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_waiting)
        {
            var timer = new Timer(this, _now + dueTime, () => callback(state));
            _waiting.Add(timer);
            return timer;
        }
    }

    private sealed class Timer(StillClock clock, TimeSpan due, Action ring) : ITimer
    {
        public TimeSpan Due => due;
        public void Ring() => ring();
        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
        public void Dispose() { lock (clock._waiting) clock._waiting.Remove(this); }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}

internal sealed class FakeSettings : ISettingsStore
{
    public AppSettings Settings { get; set; } = new();
    public bool IsDamaged { get; set; }
    public int Saves { get; private set; }

    public Task<AppSettings> LoadAsync(CancellationToken cancel = default) =>
        IsDamaged ? throw new SavedFileException("Damaged.") : Task.FromResult(Settings);

    public Task SaveAsync(AppSettings settings, CancellationToken cancel = default)
    {
        (Settings, Saves) = (settings, Saves + 1);
        return Task.CompletedTask;
    }
}

internal sealed class FakeRenderer : ICardRenderer
{
    public List<ArtRef?> Drawn { get; } = [];

    public Task<byte[]> RenderAsync(
        ArtRef? art, string name, CardFormat card, double bleedMm, double dpi, CancellationToken cancel = default)
    {
        Drawn.Add(art);
        return Task.FromResult(new byte[] { 1, 2, 3 });
    }
}

/// <summary>Knows every card unless told otherwise.</summary>
internal sealed class FakeCards : ICardDatabase
{
    public HashSet<string> Unknown { get; } = [];
    public bool IsOffline { get; set; }
    public List<string> Asked { get; } = [];
    public Func<string, CardInfo> Card { get; set; } = name => new CardInfo(name, [new CardFace(name, "", "", "")]);

    public Task<CardLookup> FindAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default)
    {
        if (IsOffline) throw new OutsideServiceException("Scryfall can't be reached.");
        Asked.AddRange(names);
        return Task.FromResult(new CardLookup(
            names.Where(n => !Unknown.Contains(n)).DistinctBy(n => n.ToUpperInvariant())
                .ToDictionary(n => n, Card, StringComparer.OrdinalIgnoreCase),
            [.. names.Where(Unknown.Contains)]));
    }
}

internal sealed class FakeNames : ICardNames
{
    public CardNameIndex Index { get; set; } = new([]);

    public Task<IReadOnlyList<string>> SuggestAsync(string typed, int most, CancellationToken cancel = default) => Task.FromResult(Index.Best(typed, most));
}

internal static class FakeServices
{
    /// <summary>What the main screen always needs, unless the test brings its own.</summary>
    public static void AddScreenFakes(this IServiceCollection services)
    {
        services.TryAddSingleton<ICardDatabase>(new FakeCards());
        services.TryAddSingleton<ICardNames>(new FakeNames());
    }
}

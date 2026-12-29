using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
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

/// <summary>Holds every picture anyone names, until it is removed. What is added is kept as text.</summary>
internal sealed class FakeImages : IImageLibrary
{
    public Dictionary<string, string> Images { get; } = [];
    public List<string> Removed { get; } = [];
    public SemaphoreSlim Removals { get; } = new(0);
    public ImageRejection? Reject { get; set; }
    public bool IsBusy { get; set; }

    /// <summary>What every picture claims to be.</summary>
    public (int Width, int Height) Size { get; set; } = (819, 1114);

    public async Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default)
    {
        if (Reject is { } reason) throw new ImageRejectedException(reason);
        using var reader = new StreamReader(untrusted);
        var image = await reader.ReadToEndAsync(cancel);
        if (Images.FirstOrDefault(i => i.Value == image).Key is { } same) return same;
        var key = $"key{Images.Count + 1}";
        Images[key] = image;
        return key;
    }

    public bool Contains(string key) => IsKey(key) && !Removed.Contains(key);

    public Stream OpenRead(string key)
    {
        byte[] header = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, .. new byte[17]];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), Size.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20), Size.Height);
        return new MemoryStream(header);
    }

    public bool Remove(string key)
    {
        if (!IsKey(key)) throw new ArgumentException("That is not an image key.");
        if (IsBusy) return false;
        Removed.Add(key);
        Removals.Release();
        return true;
    }

    private static bool IsKey(string key) => key.Length > 0 && !key.Contains(' ');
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
internal sealed class FakeCardDatabase : ICardDatabase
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

/// <summary>Offers invented art without going online.</summary>
internal sealed class FakeFinder(ArtKind kind, params ArtOption[] options) : IArtFinder
{
    public int Order { get; init; } = (int)kind;
    public Exception? Failure { get; set; }
    public TaskCompletionSource? Hold { get; set; }
    public List<string> Previews { get; } = [];
    public List<string> Pulls { get; } = [];

    public static ArtOption Option(ArtKind kind, string key, bool needsFrame = false) =>
        new(new ArtRef(kind, key, $"Style {key}"), $"Style {key}", "Somewhere") { NeedsFrame = needsFrame };

    public bool Handles(ArtRef art) => art.Kind == kind;

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, CancellationToken cancel = default) =>
        Failure is null ? Task.FromResult<IReadOnlyList<ArtOption>>(options) : Task.FromException<IReadOnlyList<ArtOption>>(Failure);

    public Task<ArtRef> FetchPreviewAsync(ArtRef art, CancellationToken cancel = default)
    {
        Previews.Add(art.Key);
        // The card back has one size, which is good enough for both.
        return Task.FromResult(art with { PreviewKey = Hash(art.Key), LibraryKey = art.IsSameArt(CardBacks.Magic) ? Hash(art.Key) : art.LibraryKey });
    }

    public async Task<ArtRef> PullFullSizeAsync(ArtRef art, CancellationToken cancel = default)
    {
        Pulls.Add(art.Key);
        if (Hold is not null) await Hold.Task.WaitAsync(cancel);
        return Failure is null ? art with { LibraryKey = Hash("full" + art.Key) } : throw Failure;
    }

    /// <summary>The art the card had when this was last asked.</summary>
    public ArtRef? LastCurrent { get; private set; }

    public Task<IReadOnlyList<ArtOption>> FindAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        LastCurrent = current;
        return FindAsync(cardName, cancel);
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

internal static class FakeServices
{
    /// <summary>What the main screen always needs, unless the test brings its own.</summary>
    public static void AddScreenFakes(this IServiceCollection services)
    {
        services.TryAddSingleton<ICardDatabase>(new FakeCardDatabase());
        services.TryAddSingleton<ICardNames>(new FakeNames());
    }
}

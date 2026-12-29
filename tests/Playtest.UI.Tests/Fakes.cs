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
    public Project? Recovery { get; set; }
    public bool DiskIsFull { get; set; }
    public bool RecoveryIsDamaged { get; set; }

    public Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancel = default) =>
        Task.FromResult<IReadOnlyList<ProjectSummary>>(
            [.. Saved.Values.Select(p => new ProjectSummary(p.Id, p.Name, p.Cards.Count, DateTimeOffset.UnixEpoch))]);

    public Task<Project> LoadAsync(Guid id, CancellationToken cancel = default) =>
        Saved.TryGetValue(id, out var p) ? Task.FromResult(p) : throw new SavedFileException("Damaged.");

    public Task SaveAsync(Project project, CancellationToken cancel = default)
    {
        Write();
        Saved[project.Id] = project;
        Recovery = null;
        return Task.CompletedTask;
    }

    public Task SaveCopyAsync(Project original, string name, CancellationToken cancel = default)
    {
        Write();
        var copy = original.CopyAs(name);
        Saved[copy.Id] = copy;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancel = default)
    {
        Saved.Remove(id);
        return Task.CompletedTask;
    }

    public Task SaveRecoveryAsync(Project project, CancellationToken cancel = default)
    {
        Write();
        Recovery = project;
        return Task.CompletedTask;
    }

    public Task<Project?> LoadRecoveryAsync(CancellationToken cancel = default) =>
        RecoveryIsDamaged ? throw new SavedFileException("Damaged.") : Task.FromResult(Recovery);

    public Task DiscardRecoveryAsync(CancellationToken cancel = default)
    {
        Recovery = null;
        return Task.CompletedTask;
    }

    private void Write()
    {
        if (DiskIsFull) throw new IOException("Disk full");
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

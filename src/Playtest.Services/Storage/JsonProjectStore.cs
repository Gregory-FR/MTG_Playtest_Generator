using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Services.Storage;

/// <summary>One JSON file per project. Files are named by ID, so any project name is safe.</summary>
public sealed class JsonProjectStore(string folder) : IProjectStore
{
    private readonly string _projects = Path.Combine(folder, "Projects");
    private readonly string _recovery = Path.Combine(folder, "recovery.json");

    // Saves and recovery copies are triggered by separate events and must not overlap.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancel = default)
    {
        if (!Directory.Exists(_projects))
            return [];

        var found = new List<ProjectSummary>();
        foreach (var path in Directory.EnumerateFiles(_projects, "*.json"))
        {
            if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out var id))
                continue;
            var savedAt = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            try
            {
                var project = await ReadAsync(path, cancel);
                found.Add(new ProjectSummary(id, project.Name, project.Cards.Count, savedAt));
            }
            catch (SavedFileException e)
            {
                found.Add(new ProjectSummary(id, Path.GetFileName(path), 0, savedAt, e.Message));
            }
        }
        return found.OrderByDescending(p => p.SavedAt).ToArray();
    }

    public Task<Project> LoadAsync(Guid id, CancellationToken cancel = default) => ReadAsync(PathFor(id), cancel);

    public Task SaveAsync(Project project, CancellationToken cancel = default) => Locked(async () =>
    {
        await VersionedJson.WriteAsync(PathFor(project.Id), project, cancel);
        File.Delete(_recovery);
    }, cancel);

    public Task SaveCopyAsync(Project original, string name, CancellationToken cancel = default) => Locked(() =>
    {
        var copy = original.CopyAs(name);
        return VersionedJson.WriteAsync(PathFor(copy.Id), copy, cancel);
    }, cancel);

    public Task DeleteAsync(Guid id, CancellationToken cancel = default) => Locked(() =>
    {
        if (File.Exists(PathFor(id)))
            File.Delete(PathFor(id));
        return Task.CompletedTask;
    }, cancel);

    public Task SaveRecoveryAsync(Project project, CancellationToken cancel = default) =>
        Locked(() => VersionedJson.WriteAsync(_recovery, project, cancel), cancel);

    public async Task<Project?> LoadRecoveryAsync(CancellationToken cancel = default) =>
        File.Exists(_recovery) ? await ReadAsync(_recovery, cancel) : null;

    public Task DiscardRecoveryAsync(CancellationToken cancel = default) => Locked(() =>
    {
        if (File.Exists(_recovery))
            File.Delete(_recovery);
        return Task.CompletedTask;
    }, cancel);

    private string PathFor(Guid id) => Path.Combine(_projects, $"{id:D}.json");

    private static async Task<Project> ReadAsync(string path, CancellationToken cancel)
    {
        var project = await VersionedJson.ReadAsync<Project>(path, cancel);
        if (project.Cards.Any(c => c is null))
            throw new SavedFileException("This file is damaged and can't be read.");
        try
        {
            SheetLayout.Create(project.Paper, project.Cutter); // refuses impossible sizes in edited files
        }
        catch (ArgumentException e)
        {
            throw new SavedFileException("This project has print settings that can't be used.", e);
        }
        return project;
    }

    private async Task Locked(Func<Task> work, CancellationToken cancel)
    {
        await _oneAtATime.WaitAsync(cancel);
        try { await work(); }
        finally { _oneAtATime.Release(); }
    }
}

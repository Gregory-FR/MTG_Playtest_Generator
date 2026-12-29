using System.Collections.Immutable;
using Playtest.Core.Projects;
using Playtest.Core.Settings;

namespace Playtest.UI;

/// <summary>What the screens share: the open project, the app settings and the saving rules.</summary>
public sealed class Workspace(IProjectStore projects, ISettingsStore settingsStore)
{
    private ProjectHistory _history = new(Project.Create());
    private bool _settingsAreDamaged;

    public event Action? Changed;

    public bool IsReady { get; private set; }
    public AppSettings Settings { get; private set; } = new();
    public Project Project => _history.Current;
    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;
    public bool HasUnsavedChanges => _history.HasUnsavedChanges;

    /// <summary>False until this project has been saved for the first time.</summary>
    public bool HasBeenSaved { get; private set; }

    /// <summary>Something went wrong that the person should know about.</summary>
    public string? Problem { get; private set; }

    public async Task StartAsync()
    {
        try
        {
            Settings = await settingsStore.LoadAsync();
        }
        catch (SavedFileException)
        {
            _settingsAreDamaged = true;
            Problem = "Your app settings can't be read, so defaults are being used. The settings file has been left as it was.";
        }

        Begin(new ProjectHistory(Settings.NewProject()), saved: false);
        try
        {
            // Unsaved work simply comes back, still unsaved. New is there for anyone who doesn't want it.
            if (await projects.LoadRecoveryAsync() is { } unsaved)
                Begin(ProjectHistory.OfUnsavedWork(Settings.WithNewBack(unsaved)), saved: (await projects.ListAsync()).Any(p => p.Id == unsaved.Id));
        }
        catch (SavedFileException)
        {
            Problem ??= "Some unsaved work was found, but it is damaged and can't be restored.";
        }
        IsReady = true;
        Notify();
    }

    public Task EditAsync(Func<Project, Project> edit, string? mergeKey = null)
    {
        _history.Apply(edit, mergeKey);
        return AfterEditAsync();
    }

    public Task UndoAsync()
    {
        _history.Undo();
        return AfterEditAsync();
    }

    public Task RedoAsync()
    {
        _history.Redo();
        return AfterEditAsync();
    }

    public async Task<bool> SaveAsync()
    {
        // Edits made while the file is being written must still count as unsaved.
        var (history, project) = (_history, Project);
        if (!await TryAsync(() => projects.SaveAsync(project), "The project couldn't be saved."))
            return false;
        if (ReferenceEquals(history.Current, project))
            history.MarkSaved();
        if (ReferenceEquals(history, _history)) // another project may have been opened meanwhile
            HasBeenSaved = true;
        Notify();
        return true;
    }

    /// <summary>Saves under a new name. The original stays as it was last saved.</summary>
    public async Task<bool> SaveAsAsync(string name)
    {
        // A project that was never saved has no original to protect, so it is just named.
        var (history, project) = (_history, Project);
        var next = HasBeenSaved ? project.CopyAs(name) : project.Rename(name);
        if (!await TryAsync(() => projects.SaveAsync(next), "The project couldn't be saved."))
            return false;
        if (!ReferenceEquals(history, _history))
            return true; // another project was opened meanwhile

        Begin(new ProjectHistory(next, isSaved: true), saved: true);
        if (ReferenceEquals(history.Current, project))
            Notify();
        else
            await EditAsync(_ => history.Current with { Id = next.Id, Name = next.Name }); // edits made meanwhile still need saving
        return true;
    }

    public async Task NewAsync()
    {
        Begin(new ProjectHistory(Settings.NewProject()), saved: false);
        await TryAsync(() => projects.DiscardRecoveryAsync(), "The unsaved copy couldn't be removed.");
        Notify();
    }

    public async Task<bool> OpenAsync(Guid id)
    {
        Project? project = null;
        if (!await TryAsync(async () => project = await projects.LoadAsync(id), "The project couldn't be opened."))
            return false;
        Begin(new ProjectHistory(Settings.WithNewBack(project!), isSaved: true), saved: true);
        await TryAsync(() => projects.DiscardRecoveryAsync(), "The unsaved copy couldn't be removed.");
        Notify();
        return true;
    }

    public Task<IReadOnlyList<ProjectSummary>> ListAsync() => projects.ListAsync();

    public async Task DuplicateAsync(ProjectSummary original)
    {
        await TryAsync(async () =>
            await projects.SaveCopyAsync(await projects.LoadAsync(original.Id), $"{original.Name} copy"),
            "The project couldn't be duplicated.");
        Notify();
    }

    public async Task DeleteAsync(Guid id)
    {
        if (await TryAsync(() => projects.DeleteAsync(id), "The project couldn't be deleted.") && id == Project.Id)
            await NewAsync();
        Notify();
    }

    /// <summary>Changes paper and cutter settings here, and for new projects from now on.</summary>
    public async Task SetPrintSetupAsync(Core.Layout.PaperSize paper, Core.Layout.CutterProfile cutter)
    {
        await EditAsync(p => p.Paper == paper && p.Cutter == cutter ? p : p with { Paper = paper, Cutter = cutter });
        Settings = Settings with { DefaultPaper = paper, DefaultCutter = cutter };
        if (!_settingsAreDamaged) // never overwrite a file that might still be rescued
            await TryAsync(() => settingsStore.SaveAsync(Settings), "Your settings couldn't be saved.");
        Notify();
    }

    public async Task SetDarkAsync(bool isDark)
    {
        Settings = Settings with { IsDark = isDark };
        if (!_settingsAreDamaged) // never overwrite a file that might still be rescued
            await TryAsync(() => settingsStore.SaveAsync(Settings), "Your settings couldn't be saved.");
        Notify();
    }

    /// <summary>Changes the card back here, and for new projects from now on.</summary>
    public async Task SetBackAsync(ArtRef back)
    {
        const int maxRemembered = 12;
        await EditAsync(p => p.Back == back ? p : p with { Back = back });
        var uploaded = Settings.UploadedBacks;
        if (back.Kind == ArtKind.Upload && uploaded.All(b => b.LibraryKey != back.LibraryKey))
            uploaded = [back, .. uploaded.Take(maxRemembered - 1)];
        // Without its picture if that can be fetched again, as it may be deleted before the next project is made.
        var next = back.CanBeFetchedAgain ? back with { LibraryKey = null, PreviewKey = null } : back;
        Settings = Settings with { DefaultBack = next, IsBackChosen = true, UploadedBacks = uploaded };
        if (!_settingsAreDamaged) // never overwrite a file that might still be rescued
            await TryAsync(() => settingsStore.SaveAsync(Settings), "Your settings couldn't be saved.");
        Notify();
    }

    /// <summary>Changes the app-wide list of Drives. Returns false, and changes nothing, if it can't be saved.</summary>
    public async Task<bool> ChangeSourcesAsync(Func<ImmutableList<ArtSource>, ImmutableList<ArtSource>> change)
    {
        if (_settingsAreDamaged)
        {
            Problem = "Your Drives can't be changed, because the app settings file can't be read and might still be rescued. " +
                      "Move settings.json out of the app's data folder and restart to begin a new one.";
            Notify();
            return false;
        }
        var next = Settings with { Sources = change(Settings.Sources) };
        if (!await TryAsync(() => settingsStore.SaveAsync(next), "Your Drives couldn't be saved."))
            return false;
        Settings = next;
        Notify();
        return true;
    }

    /// <summary>Notes where a fetched image is kept. It isn't a choice the person made, so it adds no undo step.</summary>
    public Task KeepFetchedAsync(ArtRef fetched) => AmendAsync(p => p.KeepFetched(fetched));

    /// <summary>Gives cards without art a first picture. Undo then removes a new card in one step, not its art first.</summary>
    public Task FillArtAsync(string name, ArtRef art) => AmendAsync(p => p.FillArt(name, art));

    /// <summary>Everything undo and redo can bring back.</summary>
    public IEnumerable<Project> OtherSteps => _history.OtherSteps;

    /// <summary>Notes that images were deleted, so that undo fetches them again.</summary>
    public Task ForgetImagesAsync(IReadOnlySet<string> keys) => AmendAsync(p => p.ForgetImages(keys));

    private Task AmendAsync(Func<Project, Project> note)
    {
        var before = Project;
        _history.Amend(note);
        return ReferenceEquals(before, Project) ? Task.CompletedTask : AfterEditAsync();
    }

    public void DismissProblem()
    {
        Problem = null;
        Notify();
    }

    private void Begin(ProjectHistory history, bool saved)
    {
        _history = history;
        HasBeenSaved = saved;
    }

    private async Task AfterEditAsync()
    {
        Notify();
        await TryAsync(
            () => HasUnsavedChanges ? projects.SaveRecoveryAsync(Project) : projects.DiscardRecoveryAsync(),
            "Unsaved changes can't be backed up right now. Save your project to be safe.");
    }

    private async Task<bool> TryAsync(Func<Task> work, string whenItFails)
    {
        try
        {
            await work();
            return true;
        }
        catch (SavedFileException e)
        {
            Problem = e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = $"{whenItFails} Check that the disk isn't full and the folder can be written to.";
        }
        Notify();
        return false;
    }

    private void Notify() => Changed?.Invoke();
}

using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.UI.State;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.State;

public class WorkspaceTests
{
    private readonly FakeProjects _projects = new();
    private readonly FakeSettings _settings = new();

    private async Task<Workspace> Start()
    {
        var workspace = new Workspace(_projects, _settings);
        await workspace.StartAsync();
        return workspace;
    }

    [Fact]
    public async Task Every_edit_is_backed_up_and_undoing_it_clears_the_backup()
    {
        var workspace = await Start();

        await workspace.EditAsync(p => p.AddCards("Forest"));
        Assert.Equal(workspace.Project, _projects.Recovery);

        await workspace.UndoAsync();
        Assert.Empty(workspace.Project.Cards);
        Assert.Null(_projects.Recovery);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Work_that_was_left_unsaved_on_purpose_does_not_come_back(bool isNew)
    {
        var other = Project.Create("Other");
        _projects.Saved[other.Id] = other;
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        if (isNew) await workspace.NewAsync();
        else await workspace.OpenAsync(other.Id);
        Assert.Null(_projects.Recovery);
        Assert.Empty((await Start()).Project.Cards);
    }

    [Fact]
    public async Task An_edit_made_while_saving_still_needs_saving()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        var slow = _projects.Hold = new TaskCompletionSource();
        var saving = workspace.SaveAsync();
        var editing = workspace.EditAsync(p => p.AddCards("Island"));
        slow.SetResult();
        Assert.True(await saving);
        await editing;

        Assert.Equal(2, workspace.Project.Cards.Count);
        Assert.Single(_projects.Saved[workspace.Project.Id].Cards);
        Assert.True(workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task An_edit_made_while_saving_under_a_new_name_is_kept_and_still_needs_saving()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        var slow = _projects.Hold = new TaskCompletionSource();
        var saving = workspace.SaveAsAsync("Deck");
        var editing = workspace.EditAsync(p => p.AddCards("Island"));
        slow.SetResult();
        Assert.True(await saving);
        await editing;

        Assert.Equal(("Deck", 2), (workspace.Project.Name, workspace.Project.Cards.Count));
        Assert.Single(_projects.Saved[workspace.Project.Id].Cards);
        Assert.True(workspace.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_project_begun_while_another_is_saved_stays_open_and_unnamed(bool isSaveAs)
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        var slow = _projects.Hold = new TaskCompletionSource();
        var saving = isSaveAs ? workspace.SaveAsAsync("Deck") : workspace.SaveAsync();
        var beginning = workspace.NewAsync();
        slow.SetResult();
        Assert.True(await saving);
        await beginning;

        Assert.Single(Assert.Single(_projects.Saved.Values).Cards);
        Assert.Empty(workspace.Project.Cards);
        Assert.False(workspace.HasBeenSaved);
    }

    [Fact]
    public async Task A_duplicate_is_a_separate_project_with_the_same_cards()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest", 2));
        await workspace.SaveAsAsync("Deck");
        await workspace.DuplicateAsync((await workspace.ListAsync()).Single());

        Assert.Equal(["Deck", "Deck copy"], _projects.Saved.Values.Select(p => p.Name).Order());
        Assert.All(_projects.Saved.Values, p => Assert.Equal(2, p.Cards.Count));
        Assert.Equal("Deck", workspace.Project.Name);
    }

    [Fact]
    public async Task Work_left_by_a_crash_comes_back_and_still_needs_saving()
    {
        var lost = Project.Create("Lost").AddCards("Forest", 3) with { Back = CardBacks.Star };
        _projects.Recovery = lost;
        var workspace = await Start();
        Assert.Equal(lost, workspace.Project);
        Assert.True(workspace.HasUnsavedChanges);
        Assert.False(workspace.HasBeenSaved);
        Assert.Equal(lost, _projects.Recovery); // a second crash would still not lose it
        Assert.False(workspace.CanUndo); // undo must not make it vanish
    }

    [Fact]
    public async Task Save_as_leaves_the_original_alone()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        Assert.True(await workspace.SaveAsAsync("First"));
        var original = workspace.Project;
        await workspace.EditAsync(p => p.AddCards("Island"));

        Assert.True(await workspace.SaveAsAsync("Second"));

        Assert.Equal(2, _projects.Saved.Count);
        Assert.Equal(original, _projects.Saved[original.Id]);
        Assert.Equal(("Second", 2), (workspace.Project.Name, workspace.Project.Cards.Count));
        Assert.False(workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task A_failed_save_says_so_and_keeps_the_changes_unsaved()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        _projects.DiskIsFull = true;

        Assert.False(await workspace.SaveAsync());

        Assert.NotNull(workspace.Problem);
        Assert.True(workspace.HasUnsavedChanges);
        Assert.Single(workspace.Project.Cards);
    }

    [Fact]
    public async Task A_project_that_cannot_be_opened_leaves_the_current_one_open()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));

        Assert.False(await workspace.OpenAsync(Guid.NewGuid()));

        Assert.Single(workspace.Project.Cards);
        Assert.NotNull(workspace.Problem);
    }

    [Fact]
    public async Task Damaged_settings_are_never_overwritten()
    {
        _settings.IsDamaged = true;
        var workspace = await Start();
        Assert.NotNull(workspace.Problem);

        await workspace.SetPrintSetupAsync(PaperSize.A4, CutterProfile.Default);

        await workspace.SetBackAsync(CardBacks.Star);

        Assert.Equal((PaperSize.A4, CardBacks.Star), (workspace.Project.Paper, workspace.Project.Back));
        Assert.Equal(0, _settings.Saves);
    }

    [Fact]
    public async Task The_Magic_back_replaces_the_old_automatic_one_but_never_a_chosen_one()
    {
        _settings.Settings = new() { DefaultBack = ArtRef.PlainBack }; // as saved by an older version
        var old = Project.Create("Old");
        _projects.Saved[old.Id] = old;
        var workspace = await Start();
        Assert.Equal(CardBacks.Magic, workspace.Project.Back);
        await workspace.OpenAsync(old.Id);
        Assert.Equal(CardBacks.Magic, workspace.Project.Back);

        await workspace.SetBackAsync(ArtRef.PlainBack);
        await workspace.NewAsync();
        Assert.Equal(ArtRef.PlainBack, workspace.Project.Back);
        await workspace.OpenAsync(old.Id);
        Assert.Equal(ArtRef.PlainBack, workspace.Project.Back);
    }

    [Fact]
    public async Task Damaged_recovery_does_not_stop_the_app_starting()
    {
        _projects.RecoveryIsDamaged = true;

        var workspace = await Start();

        Assert.True(workspace.IsReady);
        Assert.NotNull(workspace.Problem);
    }

    [Fact]
    public async Task Print_setup_carries_over_to_new_projects()
    {
        var workspace = await Start();
        await workspace.SetPrintSetupAsync(PaperSize.A4, new CutterProfile { BleedMm = 2 });

        await workspace.NewAsync();

        Assert.Equal((PaperSize.A4, 2), (workspace.Project.Paper, workspace.Project.Cutter.BleedMm));
        Assert.False(workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task A_new_back_can_be_undone_carries_over_to_new_projects_and_is_remembered()
    {
        var workspace = await Start();
        var mine = new ArtRef(ArtKind.Upload, "a", "Mine", "a");
        await workspace.SetBackAsync(mine);
        await workspace.SetBackAsync(CardBacks.Star);
        await workspace.SetBackAsync(mine);

        await workspace.UndoAsync();
        Assert.Equal(CardBacks.Star, workspace.Project.Back);

        await workspace.NewAsync();
        Assert.Equal(mine, workspace.Project.Back);
        Assert.Equal([mine], _settings.Settings.UploadedBacks);

        for (var i = 0; i < 20; i++)
            await workspace.SetBackAsync(new ArtRef(ArtKind.Upload, $"{i}", "x", $"{i}"));
        Assert.Equal(12, _settings.Settings.UploadedBacks.Count);
        Assert.Equal("19", _settings.Settings.UploadedBacks[0].Key);
    }

    [Fact]
    public async Task Deleting_the_open_project_starts_a_new_one()
    {
        var workspace = await Start();
        await workspace.EditAsync(p => p.AddCards("Forest"));
        await workspace.SaveAsAsync("Deck");

        await workspace.DeleteAsync(workspace.Project.Id);

        Assert.Empty(_projects.Saved);
        Assert.Empty(workspace.Project.Cards);
        Assert.False(workspace.HasBeenSaved);
    }
}

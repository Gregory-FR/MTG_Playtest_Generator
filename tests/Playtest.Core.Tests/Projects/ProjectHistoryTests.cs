using Playtest.Core.Projects;

namespace Playtest.Core.Tests.Projects;

public class ProjectHistoryTests
{
    private static ArtRef Art(string key) => new(ArtKind.Drive, key, key);

    [Fact]
    public void Undo_and_redo_walk_through_edits()
    {
        var history = new ProjectHistory(Project.Create());
        history.Apply(p => p.AddCards("Forest"));
        history.Apply(p => p.AddCards("Island"));

        history.Undo();
        Assert.Equal(["Forest"], history.Current.Cards.Select(c => c.Name));
        history.Redo();
        Assert.Equal(["Forest", "Island"], history.Current.Cards.Select(c => c.Name));
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void One_undo_restores_the_art_each_copy_had_before_flicking()
    {
        var start = Project.Create().AddCards("Forest", 2);
        var id = start.Cards[0].Id;
        var history = new ProjectHistory(start.SetArt(id, Art("original")), isSaved: true);

        foreach (var key in new[] { "x", "y", "z" })
            history.Apply(p => p.SetArt(id, Art(key), allCopies: true), mergeKey: "flick");
        history.Undo();

        Assert.Equal(["original", null], history.Current.Cards.Select(c => c.Art?.Key));
        Assert.False(history.HasUnsavedChanges);
    }

    [Fact]
    public void Saving_midway_through_flicking_keeps_the_saved_step()
    {
        var history = new ProjectHistory(Project.Create().AddCards("Forest"));
        var id = history.Current.Cards[0].Id;

        history.Apply(p => p.SetArt(id, Art("x")), "flick");
        history.MarkSaved();
        history.Apply(p => p.SetArt(id, Art("y")), "flick");
        history.Undo();

        Assert.Equal("x", history.Current.Cards[0].Art?.Key);
        Assert.False(history.HasUnsavedChanges);
    }

    [Fact]
    public void Unsaved_changes_are_tracked()
    {
        var history = new ProjectHistory(Project.Create());
        Assert.False(history.HasUnsavedChanges);

        history.Apply(p => p.AddCards("Forest"));
        Assert.True(history.HasUnsavedChanges);

        history.MarkSaved();
        Assert.False(history.HasUnsavedChanges);
        history.Undo();
        Assert.True(history.HasUnsavedChanges);
    }

    [Fact]
    public void A_new_edit_clears_redo_and_old_steps_are_dropped()
    {
        var history = new ProjectHistory(Project.Create());
        for (var i = 0; i < ProjectHistory.MaxSteps + 10; i++)
            history.Apply(p => p.AddCards("Forest"));
        history.Undo();
        history.Apply(p => p.AddCards("Island"));
        Assert.False(history.CanRedo);

        while (history.CanUndo) history.Undo();
        Assert.Equal(10, history.Current.Cards.Count);
    }
}

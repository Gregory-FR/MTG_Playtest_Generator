namespace Playtest.Core.Projects;

/// <summary>The open project, with undo and redo and a note of whether it has been saved.</summary>
public sealed class ProjectHistory(Project project, bool isSaved = false)
{
    public const int MaxSteps = 200;

    private readonly LinkedList<Project> _undo = [];
    private readonly Stack<Project> _redo = [];
    private Project? _saved = isSaved ? project : null;
    private string? _lastMergeKey;

    public Project Current { get; private set; } = project;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>True once there is something that would be lost. An untouched new project has nothing to lose.</summary>
    public bool HasUnsavedChanges => _saved is null ? CanUndo : !ReferenceEquals(_saved, Current);

    /// <param name="mergeKey">
    /// Consecutive edits with the same key undo as one step, so flicking through 20 arts
    /// takes one undo to get back to the art the card started with.
    /// </param>
    public void Apply(Func<Project, Project> edit, string? mergeKey = null)
    {
        var next = edit(Current);
        if (ReferenceEquals(next, Current))
            return;

        // Never merge across a save, or undo could not return to the saved version.
        var merge = mergeKey is not null && mergeKey == _lastMergeKey && !ReferenceEquals(_saved, Current);
        if (!merge)
        {
            _undo.AddLast(Current);
            if (_undo.Count > MaxSteps)
                _undo.RemoveFirst();
        }
        _redo.Clear();
        _lastMergeKey = mergeKey;
        Current = next;
    }

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Push(Current);
        Current = _undo.Last!.Value;
        _undo.RemoveLast();
        _lastMergeKey = null;
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.AddLast(Current);
        Current = _redo.Pop();
        _lastMergeKey = null;
    }

    public void MarkSaved() => _saved = Current;
}

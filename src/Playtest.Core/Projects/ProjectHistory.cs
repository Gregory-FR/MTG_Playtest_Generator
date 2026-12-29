namespace Playtest.Core.Projects;

/// <summary>The open project, with undo and redo and a note of whether it has been saved.</summary>
public sealed class ProjectHistory(Project project, bool isSaved = false)
{
    public const int MaxSteps = 200;

    private readonly LinkedList<Project> _undo = [];
    private readonly Stack<Project> _redo = [];
    private Project? _saved = isSaved ? project : null;
    private string? _lastMergeKey;
    private bool _startsUnsaved;

    /// <summary>Work that was found again after the app closed without saving it.</summary>
    public static ProjectHistory OfUnsavedWork(Project project) => new(project) { _startsUnsaved = true };

    public Project Current { get; private set; } = project;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Everything undo and redo can bring back.</summary>
    public IEnumerable<Project> OtherSteps => _undo.Concat(_redo);

    /// <summary>True once there is something that would be lost. An untouched new project has nothing to lose.</summary>
    public bool HasUnsavedChanges => _saved is null ? _startsUnsaved || CanUndo : !ReferenceEquals(_saved, Current);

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

    /// <summary>
    /// Updates every remembered step without adding one. For facts that are true whatever is undone,
    /// such as where a fetched image is kept.
    /// </summary>
    public void Amend(Func<Project, Project> note)
    {
        for (var step = _undo.First; step is not null; step = step.Next)
            step.Value = note(step.Value);
        var redo = _redo.Reverse().Select(note).ToArray();
        _redo.Clear();
        foreach (var step in redo)
            _redo.Push(step);

        if (ReferenceEquals(_saved, Current))
            _lastMergeKey = null; // the next edit must still be able to undo back to here
        Current = note(Current);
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

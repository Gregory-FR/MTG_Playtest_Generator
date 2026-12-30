using Playtest.Core.Creator;

namespace Playtest.UI.Features.Creator;

/// <summary>What the person paints with, and how to take it back.</summary>
public sealed class Brush
{
    public const double MinSize = .5, MaxSize = 15;

    private readonly Stack<IReadOnlyList<BrushStroke>?> _before = [];

    /// <summary>In millimetres on the card.</summary>
    public double Size { get; set; } = 4;
    public bool IsErasing { get; set; }
    public bool CanUndo => _before.Count > 0;

    public IReadOnlyList<BrushStroke> Add(IReadOnlyList<BrushStroke>? strokes, BrushStroke stroke)
    {
        _before.Push(strokes);
        return [.. strokes ?? [], stroke];
    }

    public IReadOnlyList<BrushStroke>? Clear(IReadOnlyList<BrushStroke>? strokes)
    {
        _before.Push(strokes);
        return null;
    }

    public IReadOnlyList<BrushStroke>? Undo() => _before.Pop();
}

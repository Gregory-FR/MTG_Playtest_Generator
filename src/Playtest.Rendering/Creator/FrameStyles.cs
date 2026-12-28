using Playtest.Core.Creator;

namespace Playtest.Rendering.Creator;

/// <summary>Every frame style the app has. Later registrations replace earlier ones with the same ID.</summary>
public sealed class FrameStyles
{
    private readonly Dictionary<string, IFrameStyle> _byId = [];

    public FrameStyles(IEnumerable<IFrameStyle> styles)
    {
        foreach (var style in styles)
            _byId[style.Info.Id] = style;
        All = [.. _byId.Values];
        if (All.Count == 0)
            throw new ArgumentException("There must be at least one frame style.", nameof(styles));
    }

    public IReadOnlyList<IFrameStyle> All { get; }

    /// <summary>A card saved with a style that has since gone still has to be drawn.</summary>
    public IFrameStyle Find(string id) =>
        _byId.GetValueOrDefault(id) ?? _byId.GetValueOrDefault(FrameStyleIds.Standard) ?? All[0];
}

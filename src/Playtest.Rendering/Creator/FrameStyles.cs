using Playtest.Core.Creator;
using Playtest.Rendering.Creator.Frames;
using Playtest.Rendering.Creator.Real;

namespace Playtest.Rendering.Creator;

/// <summary>Every frame style the app has, in the order they are offered. Add another here.</summary>
internal sealed class FrameStyles
{
    private readonly Dictionary<string, IFrameStyle> _byId;

    public FrameStyles(FrameParts parts)
    {
        All =
        [
            new StandardFrame(), new BorderlessFrame(), new LandFrame(), new PlaneswalkerFrame(), new SagaFrame(), new TokenFrame(),
            .. AlternateFrames.All, .. RealFrames.All(parts),
        ];
        _byId = All.ToDictionary(s => s.Info.Id);
    }

    public IReadOnlyList<IFrameStyle> All { get; }

    /// <summary>A card saved with a style that has since gone still has to be drawn.</summary>
    public IFrameStyle Find(string id) => _byId.GetValueOrDefault(id) ?? _byId[FrameStyleIds.Standard];
}

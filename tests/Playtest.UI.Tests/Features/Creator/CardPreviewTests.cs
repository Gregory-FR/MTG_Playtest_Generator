using Playtest.Core.Creator;
using Playtest.UI.Features.Creator;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Creator;

public sealed class CardPreviewTests
{
    [Fact]
    public async Task Gaps_are_filled_finely_only_once_the_art_lies_still()
    {
        var renderer = new FakeCreatorRenderer { IsRough = true };
        var shown = 0;
        var preview = new CardPreview(renderer, _ => shown++);
        var face = new CustomFace { Name = "Card" };

        var drawing = preview.DrawAsync(face);
        while (shown == 0) await Task.Delay(5, TestContext.Current.CancellationToken);
        await preview.DrawAsync(face with { Crop = new(.5) }); // moved before the fine drawing starts
        await drawing;
        Assert.Equal([true, true, false], renderer.Quick);
        Assert.Equal(3, shown);

        (renderer.IsRough, _) = (false, 0);
        renderer.Quick.Clear();
        await preview.DrawAsync(face);
        Assert.Equal([true], renderer.Quick);
    }

    [Fact]
    public async Task Moving_the_art_leaves_the_frame_and_the_text_as_they_were()
    {
        var renderer = new FakeCreatorRenderer();
        DrawnCard? last = null;
        var preview = new CardPreview(renderer, card => last = card);
        var face = new CustomFace { Name = "Card", ArtKey = "art" };

        await preview.DrawAsync(face);
        var (frame, words) = (last!.Frame, last.Words);
        Assert.NotNull(frame);
        await preview.DrawAsync(face with { Crop = new(2) });
        Assert.Same(frame, last.Frame);
        Assert.Same(words, last.Words);
        await preview.DrawAsync(face with { Name = "Other", Crop = new(2) });
        Assert.NotSame(words, last.Words);
        Assert.Equal([false, true, false], renderer.ArtOnly);
    }
}

using Playtest.Core.Creator;
using Playtest.UI.Features.Creator;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Creator;

public sealed class CardPreviewTests
{
    [Fact]
    public async Task Gaps_are_filled_finely_only_once_the_art_lies_still()
    {
        var renderer = new FakeCreatorRenderer();
        var shown = 0;
        var preview = new CardPreview(renderer, _ => shown++);
        var face = new CustomFace { Name = "Card", Crop = ArtCrop.Default with { FillsGaps = true } };

        var drawing = preview.DrawAsync(face);
        while (shown == 0) await Task.Delay(5, TestContext.Current.CancellationToken);
        await preview.DrawAsync(face); // moved again before the fine drawing starts
        await drawing;
        Assert.Equal([true, true, false], renderer.Quick);
        Assert.Equal(3, shown);

        renderer.Quick.Clear();
        await preview.DrawAsync(new CustomFace { Name = "Card" });
        Assert.Equal([false], renderer.Quick);
    }
}

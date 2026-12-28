using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using SkiaSharp;

namespace Playtest.Rendering.Tests;

public class BuiltInBacksTests
{
    private static async Task<SKBitmap> Render(ArtRef art) => SKBitmap.Decode(await new CardRenderer(new NoLibrary()).RenderAsync(
        art, "Card back", CardFormat.Standard, ArtGeometry.MpcBleedMm, 254, TestContext.Current.CancellationToken));

    public static TheoryData<string> Keys => [.. CardBacks.BuiltIn.Select(b => b.Key)];

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Every_back_is_drawn_with_one_plain_colour_out_to_the_edge(string key)
    {
        using var result = await Render(CardBacks.BuiltIn.Single(b => b.Key == key));

        var border = result.GetPixel(0, 0);
        Assert.Equal(255, border.Alpha);
        Assert.NotEqual(new SKColor(0x24, 0x28, 0x2D), border); // the placeholder
        for (var x = 0; x < result.Width; x++)
            Assert.Equal((border, border), (result.GetPixel(x, 60), result.GetPixel(x, result.Height - 61)));
        Assert.NotEqual(border, result.GetPixel(result.Width / 2, result.Height / 2));
    }

    [Theory]
    [InlineData("facets-back")]
    [InlineData("waves-back")]
    [InlineData("star-back")]
    public async Task Patterns_look_the_same_upside_down(string key)
    {
        using var result = await Render(CardBacks.BuiltIn.Single(b => b.Key == key));

        var different = 0;
        for (var y = 0; y < result.Height / 2; y += 3)
        {
            for (var x = 0; x < result.Width; x += 3)
            {
                var (a, b) = (result.GetPixel(x, y), result.GetPixel(result.Width - 1 - x, result.Height - 1 - y));
                if (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue) > 60)
                    different++;
            }
        }
        Assert.InRange(different, 0, 50); // a few edge pixels may round differently
    }

    [Fact]
    public async Task A_back_from_another_version_becomes_a_placeholder()
    {
        using var result = await Render(new ArtRef(ArtKind.BuiltIn, "from-the-future", "?"));
        Assert.Equal(new SKColor(0x24, 0x28, 0x2D), result.GetPixel(0, 0));
    }

    private sealed class NoLibrary : IImageLibrary
    {
        public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
        public bool Contains(string key) => false;
        public Stream OpenRead(string key) => throw new NotSupportedException();
    }
}

using Playtest.Core.Layout;
using Playtest.Rendering.Creator;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

public sealed class EdgeFillTests
{
    private static readonly RectMm Area = new(0, 0, 60, 80);

    // Ten pixels to the millimetre.
    private static SKBitmap Fill(Func<int, int, SKColor> colour, RectMm picture, int width = 400, int height = 400, bool isQuick = false)
    {
        using var source = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                source.SetPixel(x, y, colour(x, y));
        var result = new SKBitmap(600, 800);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Magenta);
        canvas.Scale(10);
        var art = new OpenedArt(SKImage.FromBitmap(source), width, height);
        EdgeFill.Draw(canvas, new EdgeFill().For("art", art, picture, Area, isQuick, TestContext.Current.CancellationToken), art, picture, Area, CustomCardRenderer.Shrinking);
        return result;
    }

    private static void AssertNear(SKColor expected, SKColor actual, int most = 6) =>
        Assert.True(Math.Abs(expected.Red - actual.Red) + Math.Abs(expected.Green - actual.Green) + Math.Abs(expected.Blue - actual.Blue) <= most, $"{expected} expected, {actual} found");

    [Fact]
    public void Every_gap_takes_the_colour_of_the_edge_beside_it()
    {
        SKColor top = new(200, 40, 40), bottom = new(40, 40, 200), middle = new(0, 255, 0);
        using var drawn = Fill((_, y) => y < 60 ? top : y >= 340 ? bottom : middle, new(0, 20, 60, 40));
        foreach (var x in new[] { 5, 300, 595 })
        {
            AssertNear(top, drawn.GetPixel(x, 5));
            AssertNear(top, drawn.GetPixel(x, 203)); // no line where the picture begins
            AssertNear(bottom, drawn.GetPixel(x, 795));
            AssertNear(middle, drawn.GetPixel(x, 400));
        }
    }

    [Fact]
    public void Only_the_outermost_pixels_count()
    {
        using var drawn = Fill((x, _) => x < 40 ? SKColors.White : SKColors.Black, new(20, 0, 80, 80));
        AssertNear(SKColors.White, drawn.GetPixel(10, 400));
    }

    [Fact]
    public void Colours_along_an_edge_stay_where_they_are_and_blend_further_out()
    {
        using var drawn = Fill((x, _) => x < 200 ? SKColors.Red : SKColors.Blue, new(0, 40, 60, 40));
        AssertNear(SKColors.Red, drawn.GetPixel(50, 390));
        AssertNear(SKColors.Blue, drawn.GetPixel(550, 390));
        Assert.InRange(drawn.GetPixel(290, 10).Red - drawn.GetPixel(310, 10).Red, 0, 30);
    }

    [Fact]
    public void A_change_towards_the_edge_carries_on_a_little()
    {
        // Lighter towards the top, by one step in every pixel.
        using var drawn = Fill((_, y) => { var v = (byte)Math.Max(60, 150 - y); return new(v, v, v); }, new(0, 40, 60, 40));
        Assert.InRange((int)drawn.GetPixel(300, 390).Red, 140, 160);
        Assert.InRange((int)drawn.GetPixel(300, 5).Red, 148, 180);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_thing_cut_off_by_the_edge_ends_and_the_backdrop_closes_behind_it(bool isQuick)
    {
        SKColor sky = new(150, 170, 200), post = new(170, 60, 40);
        using var drawn = Fill((x, _) => x is >= 170 and < 230 ? post : sky, new(0, 40, 60, 60), isQuick: isQuick);
        AssertNear(post, drawn.GetPixel(300, 385), 60);
        AssertNear(sky, drawn.GetPixel(300, 100), 12);
        AssertNear(sky, drawn.GetPixel(100, 200), 12);
    }

    [Fact]
    public void Without_a_gap_nothing_is_filled()
    {
        using var image = SKImage.Create(new SKImageInfo(10, 10));
        Assert.Null(new EdgeFill().For("art", new OpenedArt(image, 10, 10), new(-1, -1, 90, 90), Area, false, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Corners_and_tiny_or_see_through_pictures_leave_no_hole()
    {
        foreach (var (picture, width, height) in new[] { (new RectMm(10, 10, 40, 60), 400, 400), (new(30, 20, .1, 50), 1, 500), (new(30, 40, 5, 5), 1, 1) })
            foreach (var colour in new[] { new SKColor(90, 120, 60), SKColors.Transparent })
            {
                using var drawn = Fill((_, _) => colour, picture, width, height);
                foreach (var (x, y) in new[] { (1, 1), (598, 1), (1, 798), (598, 798), (300, 60) })
                    AssertNear(colour.Alpha == 0 ? SKColors.White : colour, drawn.GetPixel(x, y));
            }
    }
}

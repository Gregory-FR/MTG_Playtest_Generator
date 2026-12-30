using Playtest.Core.Layout;
using Playtest.Rendering.Creator;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

public class ArtFocusTests
{
    // A head at (240, 100) on a tall body.
    private static SKImage Figure(int width = 700, int height = 760, float headX = 240)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.DarkRed })
        {
            canvas.Clear(new SKColor(235, 236, 240));
            canvas.DrawCircle(headX, 100, 35, paint);
            canvas.DrawRect(new SKRect(headX - 60, 130, headX + 60, height), paint);
        }
        return SKImage.FromBitmap(bitmap);
    }

    [Fact]
    public void The_subject_is_found_on_a_plain_background()
    {
        using var picture = Figure();
        var focus = ArtFocus.Of(picture);
        Assert.Equal(65.0 / 760, focus.Subject.Top, .015);
        Assert.Equal(240.0 / 700, focus.HeadX, .02);
        Assert.InRange(focus.PlainTop, .05, 65.0 / 760);
        Assert.Same(focus, ArtFocus.Of(picture));
    }

    public static TheoryData<RectMm, RectMm> Windows => new()
    {
        { new(4.5, 10, 54, 39), new(4.5, 10, 54, 39) }, // an ordinary frame
        { new(-3, -3, 69, 94), new(0, 10, 63, 39) }, // borderless, with boxes over it
        { new(33, 9, 27, 64), new(33, 9, 27, 64) }, // a saga
        { new(4, 8, 55, 33), new(4, 8, 55, 33) },
    };

    [Theory, MemberData(nameof(Windows))]
    public void The_head_shows_in_a_window_of_any_shape(RectMm area, RectMm seen)
    {
        using var picture = Figure();
        var placed = ArtFocus.Of(picture).Place(700, 760, area, seen);
        double X(double x) => placed.X + x / 700 * placed.Width;
        double Y(double y) => placed.Y + y / 760 * placed.Height;

        Assert.InRange(Y(65), seen.Y, seen.Y + seen.Height * .2);
        Assert.InRange(X(205), seen.X, seen.Right);
        Assert.InRange(X(275), seen.X, seen.Right);
        Assert.Equal(1, Math.Max(area.Width / placed.Width, area.Height / placed.Height), 6); // never zoomed in
        // It reaches the other three sides, and isn't stretched.
        Assert.True(placed.X <= area.X + 1e-6 && placed.Right >= area.Right - 1e-6 && placed.Bottom >= area.Bottom - 1e-6);
        Assert.Equal(700.0 / 760, placed.Width / placed.Height, 6);
    }

    [Theory]
    [InlineData(626, 457)]
    [InlineData(300, 900)]
    [InlineData(1, 1)]
    public void A_picture_with_no_clear_subject_still_fills_the_window(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        var random = new Random(5);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                bitmap.SetPixel(x, y, new SKColor((uint)random.Next() | 0xFF000000));
        using var picture = SKImage.FromBitmap(bitmap);
        var area = new RectMm(4.5, 10, 54, 39);
        var placed = ArtFocus.Of(picture).Place(width, height, area, area);
        Assert.True(placed.X <= area.X + 1e-6 && placed.Y <= area.Y + 1e-6 && placed.Right >= area.Right - 1e-6 && placed.Bottom >= area.Bottom - 1e-6);
    }

    [Fact]
    public void A_full_scene_just_fills_a_full_art_card()
    {
        // Busy but for a calm strip on top, as a scene with sky has.
        using var bitmap = new SKBitmap(626, 457);
        var random = new Random(5);
        for (var y = 0; y < 457; y++)
            for (var x = 0; x < 626; x++)
                bitmap.SetPixel(x, y, y < 80 ? new SKColor((byte)(x / 3), 90, 200) : new SKColor((uint)random.Next() | 0xFF000000));
        using var picture = SKImage.FromBitmap(bitmap);
        var area = new RectMm(-3, -3, 69, 86);
        var placed = ArtFocus.Of(picture).Place(626, 457, area, new RectMm(4, 10, 55, 39));
        Assert.Equal((area.Y, area.Height), (placed.Y, placed.Height));
    }
}

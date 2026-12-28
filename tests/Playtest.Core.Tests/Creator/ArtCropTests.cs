using Playtest.Core.Creator;
using Playtest.Core.Layout;

namespace Playtest.Core.Tests.Creator;

public class ArtCropTests
{
    private static readonly RectMm Area = new(3, 10, 57, 38);

    [Theory]
    [InlineData(4000, 1000)]
    [InlineData(1000, 4000)]
    [InlineData(570, 380)]
    public void Art_of_any_shape_fills_its_area_to_begin_with(int width, int height)
    {
        var placed = ArtCrop.Default.Place(width, height, Area);

        Assert.True(placed.X <= Area.X + 1e-9 && placed.Y <= Area.Y + 1e-9 && placed.Right >= Area.Right - 1e-9 && placed.Bottom >= Area.Bottom - 1e-9);
        Assert.Equal((double)width / height, placed.Width / placed.Height, 6); // never stretched
        Assert.True(Math.Abs(placed.Width - Area.Width) < 1e-9 || Math.Abs(placed.Height - Area.Height) < 1e-9);
    }

    [Fact]
    public void A_crop_means_the_same_for_a_small_preview_and_the_full_size_art()
    {
        var crop = new ArtCrop(2.5, .3, .6);
        var (small, large) = (crop.Place(300, 200, Area), crop.Place(6000, 4000, Area));

        Assert.Equal(large.X, small.X, 6);
        Assert.Equal(large.Y, small.Y, 6);
        Assert.Equal(large.Width, small.Width, 6);
    }

    [Fact]
    public void Dragging_moves_the_art_with_the_pointer_and_stops_at_its_edge()
    {
        var before = new ArtCrop(2).Place(1000, 1000, Area);

        var moved = new ArtCrop(2).Drag(5, -4, Area, before).Place(1000, 1000, Area);
        Assert.Equal((before.X + 5, before.Y - 4), (Math.Round(moved.X, 6), Math.Round(moved.Y, 6)));

        var far = new ArtCrop(2).Drag(9999, -9999, Area, before);
        var stopped = far.Place(1000, 1000, Area);
        Assert.Equal(Area.X, stopped.X, 6);
        Assert.Equal(Area.Bottom, stopped.Bottom, 6);

        // Coming back responds at once, however far past the edge the pointer went.
        Assert.Equal(Area.X - 1, far.Drag(-1, 0, Area, stopped).Place(1000, 1000, Area).X, 6);
    }

    [Fact]
    public void Zoom_has_limits_and_damaged_numbers_are_harmless()
    {
        Assert.Equal(ArtCrop.MaxZoom, new ArtCrop(4.9).ZoomBy(10).Zoom);
        Assert.Equal(ArtCrop.MinZoom, new ArtCrop().ZoomBy(.0001).Zoom);

        var placed = new ArtCrop(double.NaN, double.PositiveInfinity, -5).Place(100, 100, Area);
        Assert.True(double.IsFinite(placed.X) && double.IsFinite(placed.Y) && placed.Width > 0);
        Assert.Equal(Area.Y, placed.Y, 6);
    }
}

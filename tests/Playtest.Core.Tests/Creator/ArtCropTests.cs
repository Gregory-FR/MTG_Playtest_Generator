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

        var moved = new ArtCrop(2).Drag(5, -4, new(Area, before)).Place(1000, 1000, Area);
        Assert.Equal((before.X + 5, before.Y - 4), (Math.Round(moved.X, 6), Math.Round(moved.Y, 6)));

        var far = new ArtCrop(2).Drag(9999, -9999, new(Area, before));
        var stopped = far.Place(1000, 1000, Area);
        Assert.True(stopped.X < Area.Right - 5 && stopped.Bottom > Area.Y + 5);

        // Coming back responds at once, however far past the edge the pointer went.
        Assert.Equal(stopped.X - 1, far.Drag(-1, 0, new(Area, stopped)).Place(1000, 1000, Area).X, 6);
    }

    [Fact]
    public void Zoom_has_limits_and_damaged_numbers_are_harmless()
    {
        Assert.Equal(ArtCrop.MaxZoom, new ArtCrop(4.9).ZoomBy(10).Zoom);
        Assert.Equal(ArtCrop.MinZoom, new ArtCrop().ZoomBy(.0001).Zoom);

        var placed = new ArtCrop(double.NaN, double.PositiveInfinity, -5).Place(100, 100, Area);
        Assert.True(double.IsFinite(placed.X) && double.IsFinite(placed.Y) && placed.Width > 0);
        Assert.True(placed.Y < Area.Bottom);
    }

    [Fact]
    public void Art_goes_past_the_edges_but_never_out_of_reach()
    {
        var free = ArtCrop.Default;
        var start = free.Place(1000, 1000, Area);
        Assert.Equal(ArtCrop.Default.Place(1000, 1000, Area), start);

        var moved = free.Drag(20, -30, new(Area, start)).Place(1000, 1000, Area);
        Assert.Equal((start.X + 20, start.Y - 30), (Math.Round(moved.X, 6), Math.Round(moved.Y, 6)));

        foreach (var (dx, dy) in new[] { (9999, 9999), (-9999, -9999) })
            foreach (var zoom in new[] { .25, 1, 5 })
            {
                var far = (free with { Zoom = zoom }).Drag(dx, dy, new(Area, start)).Place(1000, 1000, Area);
                Assert.True(Math.Min(far.Right, Area.Right) - Math.Max(far.X, Area.X) > 2 && Math.Min(far.Bottom, Area.Bottom) - Math.Max(far.Y, Area.Y) > 2);
            }
    }

    [Fact]
    public void An_automatic_crop_carries_on_by_hand_from_where_it_was()
    {
        var byHand = new ArtCrop(1.7, .4, .55);
        var placed = byHand.Place(900, 700, Area);

        var taken = ArtCrop.Automatic.ByHand(new(Area, placed));
        Assert.False(taken.IsAutomatic);
        var again = taken.Place(900, 700, Area);
        Assert.Equal(placed.X, again.X, 6);
        Assert.Equal(placed.Y, again.Y, 6);
        Assert.Equal(placed.Width, again.Width, 6);
        Assert.Same(byHand, byHand.ByHand(new(Area, placed)));
        Assert.Same(ArtCrop.Automatic, ArtCrop.Automatic.ByHand(null)); // nothing drawn yet to go by
    }

    [Fact]
    public void Each_side_is_cut_by_itself_and_something_always_stays()
    {
        var picture = new RectMm(10, 20, 100, 50);
        var crop = ArtCrop.Automatic.CutTo(ArtSide.Left, .1).CutTo(ArtSide.Bottom, .8);
        var kept = crop.Kept(picture);
        Assert.Equal((20, 20, 90, 40), (Math.Round(kept.X, 6), Math.Round(kept.Y, 6), Math.Round(kept.Width, 6), Math.Round(kept.Height, 6)));
        Assert.Equal(picture.X, crop.Whole(kept).X, 6);
        Assert.Equal(picture.Height, crop.Whole(kept).Height, 6);

        Assert.True(crop.CutTo(ArtSide.Right, -4).Kept(picture).Width > 4);
        Assert.False(crop.CutTo(ArtSide.Left, -4).CutTo(ArtSide.Bottom, 4).IsCut);
        Assert.Equal(crop, (crop with { IsAutomatic = false, Zoom = 3, X = .2 }).PutBack() with { Zoom = crop.Zoom });
        var damaged = new ArtCrop { CutLeft = double.NaN, CutRight = 7, CutTop = .9, CutBottom = .9 }.Kept(picture);
        Assert.True(damaged is { Width: > 0, Height: > 0 });
    }

    [Theory]
    [InlineData(745, 1040, 0)]
    [InlineData(816, 1110, 3.175)]
    public void Only_the_art_of_a_whole_card_is_used(int width, int height, double bleed)
    {
        var kept = ArtCrop.OfWholeCard(width, height).Kept(CardFormat.Standard.WithBleed(bleed));
        Assert.Equal(4.9, kept.X, .2);
        Assert.Equal(63 - 4.9, kept.Right, .2);
        Assert.InRange(kept.Y, 9.5, 11);
        Assert.InRange(kept.Bottom, 48, 49.5);
    }
}

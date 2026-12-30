using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Rendering.Cards;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Cards;

public class CardRendererTests
{
    private readonly FakeLibrary _library = new();

    private async Task<SKBitmap> Render(ArtRef? art, double bleed, double dpi = 254)
    {
        var png = await new CardRenderer(_library).RenderAsync(
            art, "Forest", CardFormat.Standard, bleed, dpi, TestContext.Current.CancellationToken);
        return SKBitmap.Decode(png);
    }

    private ArtRef Art(int width, int height, Action<SKCanvas> draw)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap)) draw(canvas);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        _library.Images["key"] = data.ToArray();
        return new ArtRef(ArtKind.Upload, "x", "x", "key");
    }

    private static void Fill(SKCanvas canvas, SKColor colour, SKRect area)
    {
        using var paint = new SKPaint { Color = colour };
        canvas.DrawRect(area, paint);
    }

    // MPC asks for about 816 x 1110 at 300 DPI; 1 pixel is 0.085 mm.
    [Theory]
    [InlineData(0, 254, 630, 880)]
    [InlineData(1.5, 254, 660, 910)]
    [InlineData(3.175, 300, 819, 1114)]
    public async Task The_image_is_exactly_the_size_asked_for(double bleed, double dpi, int width, int height)
    {
        using var result = await Render(ArtRef.PlainBack, bleed, dpi);
        Assert.Equal((width, height), (result.Width, result.Height));
    }

    [Fact]
    public async Task Art_with_its_own_bleed_is_trimmed_so_the_card_stays_true_to_size()
    {
        // 10 pixels per mm: a red 63 x 88 mm card with blue bleed around it.
        var art = Art(694, 944, c =>
        {
            c.Clear(SKColors.Blue);
            Fill(c, SKColors.Red, SKRect.Create(32, 32, 630, 880));
        });

        using var result = await Render(art, 1.5);

        Assert.Equal(SKColors.Blue, result.GetPixel(5, 455));
        Assert.Equal(SKColors.Red, result.GetPixel(22, 455));
        Assert.Equal(SKColors.Red, result.GetPixel(637, 455));
        Assert.Equal(SKColors.Blue, result.GetPixel(655, 455));
    }

    [Fact]
    public async Task Art_without_bleed_is_continued_outwards()
    {
        var art = Art(630, 880, c =>
        {
            c.Clear(SKColors.Red);
            Fill(c, SKColors.Lime, SKRect.Create(0, 0, 315, 880));
        });

        using var result = await Render(art, 3);

        Assert.Equal(SKColors.Lime, result.GetPixel(2, 470));
        Assert.Equal(SKColors.Red, result.GetPixel(687, 470));
        Assert.Equal(255, result.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public async Task A_plain_border_carries_on_without_bringing_back_what_is_inside_it()
    {
        // Red begins 2 mm inside the cut line, so mirrored it would come back 2 mm outside.
        var art = Art(630, 880, c =>
        {
            c.Clear(new SKColor(10, 10, 12));
            Fill(c, SKColors.Red, SKRect.Create(20, 20, 590, 840));
        });
        using var result = await Render(art, 3);
        Assert.Equal(SKColors.Red, result.GetPixel(330, 470));
        foreach (var (x, y) in new[] { (4, 470), (655, 470), (330, 4), (330, 935) })
            Assert.Equal(new SKColor(10, 10, 12), result.GetPixel(x, y));
    }

    [Fact]
    public async Task A_plain_picture_fills_the_card_without_being_squashed()
    {
        // Filling 91 mm of height makes the square in the middle 45.5 mm.
        var art = Art(1000, 500, c =>
        {
            c.Clear(SKColors.Blue);
            Fill(c, SKColors.Red, SKRect.Create(375, 125, 250, 250));
        });

        using var result = await Render(art, 1.5);

        Assert.Equal(SKColors.Blue, result.GetPixel(95, 455));
        Assert.Equal(SKColors.Red, result.GetPixel(109, 455));
        Assert.Equal(SKColors.Blue, result.GetPixel(330, 220));
        Assert.Equal(SKColors.Red, result.GetPixel(330, 234));
        Assert.Equal(SKColors.Blue, result.GetPixel(0, 0));
    }

    [Fact]
    public async Task See_through_corners_are_filled_with_the_border_colour()
    {
        var art = Art(630, 880, c =>
        {
            using var paint = new SKPaint { Color = SKColors.Navy };
            c.DrawRoundRect(SKRect.Create(630, 880), 30, 30, paint);
        });

        using var result = await Render(art, 1.5);

        Assert.Equal(SKColors.Navy, result.GetPixel(16, 16)); // the cut corner
        Assert.Equal(SKColors.Navy, result.GetPixel(0, 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task White_paper_at_rounded_corners_is_filled_but_a_white_card_is_left_alone(bool isBlackBorder)
    {
        var art = Art(630, 880, c =>
        {
            c.Clear(SKColors.White);
            using var paint = new SKPaint { Color = isBlackBorder ? SKColors.Black : SKColors.White };
            c.DrawRoundRect(SKRect.Create(630, 880), 30, 30, paint);
            Fill(c, SKColors.Red, SKRect.Create(40, 40, 550, 800));
        });

        using var result = await Render(art, 1.5);

        var border = isBlackBorder ? SKColors.Black : SKColors.White;
        foreach (var (x, y) in new[] { (0, 0), (16, 16), (643, 16), (16, 893), (659, 909), (330, 5) })
            Assert.Equal(border, result.GetPixel(x, y));
        Assert.Equal(SKColors.Red, result.GetPixel(330, 455));
    }

    [Fact]
    public async Task Art_missing_from_the_library_becomes_a_named_placeholder()
    {
        using var result = await Render(new ArtRef(ArtKind.Drive, "x", "x", new string('b', 64)), 1.5);
        Assert.Equal(new SKColor(0x24, 0x28, 0x2D), result.GetPixel(1, 1));
    }
}

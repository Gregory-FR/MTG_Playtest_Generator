using System.Text;
using Playtest.Rendering.Creator.Real;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Creator;

public class SimpleSvgTests
{
    private static SKBitmap Draw(string inside)
    {
        using var picture = SimpleSvg.Read(Encoding.UTF8.GetBytes(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"100\" height=\"100\">{inside}</svg>"));
        var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.DrawPicture(picture);
        return bitmap;
    }

    [Fact]
    public void Shading_can_borrow_its_colours_from_another_part_of_the_file()
    {
        using var drawn = Draw("""
            <defs><linearGradient id="a"><stop offset="0" style="stop-color:#ff0000"/><stop offset="100%" stop-color="#0000ff"/></linearGradient>
            <linearGradient id="b" xlink:href="#a" gradientUnits="userSpaceOnUse" x1="0" x2="100" y1="0" y2="0"/></defs>
            <rect width="100" height="100" style="fill:url(#b)"/>
            """);
        Assert.True(drawn.GetPixel(4, 50).Red > 230 && drawn.GetPixel(96, 50).Blue > 230);
        Assert.InRange(drawn.GetPixel(50, 50).Red, 110, 145);
    }

    [Fact]
    public void Outlines_and_copies_are_drawn()
    {
        using var drawn = Draw("""<circle id="c" cx="20" cy="20" r="10" fill="#00ff00" stroke="#000000" stroke-width="4"/><use xlink:href="#c" x="50" y="50"/>""");
        Assert.Equal(new SKColor(0, 255, 0), drawn.GetPixel(70, 70));
        Assert.Equal(SKColors.Black, drawn.GetPixel(70, 59));
    }

    [Theory]
    [InlineData("""<use id="me" xlink:href="#me"/>""")]
    [InlineData("""<use xlink:href="https://example.com/x.svg#a"/>""")]
    [InlineData("""<rect width="9" height="9" fill="url(https://example.com/x)"/>""")]
    [InlineData("""<image href="https://example.com/x.png"/>""")]
    [InlineData("<script>alert(1)</script>")]
    public void Anything_that_leads_elsewhere_is_refused(string inside) =>
        Assert.Throws<InvalidDataException>(() => Draw(inside));
}

using System.Text;
using Playtest.Core.Images;
using Playtest.Services.Images;
using SkiaSharp;

namespace Playtest.Services.Tests.Images;

public class WorkerImageSanitizerTests
{
    private static Task<CleanImage> Clean(byte[] file, ImageLimits? limits = null) =>
        new WorkerImageSanitizer(limits).SanitizeAsync(new MemoryStream(file), TestContext.Current.CancellationToken);

    private static async Task AssertRejected(ImageRejection reason, byte[] file, ImageLimits? limits = null) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<ImageRejectedException>(() => Clean(file, limits))).Reason);

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task Real_images_come_back_as_a_matching_png(SKEncodedImageFormat format)
    {
        var clean = await Clean(TestImages.Make(format));

        using var bitmap = SKBitmap.Decode(clean.Png);
        Assert.Equal((60, 40), (bitmap.Width, bitmap.Height));
        Assert.Equal((60, 40), (clean.Width, clean.Height));
        AssertNear(SKColors.Blue, bitmap.GetPixel(10, 20));
        AssertNear(SKColors.Red, bitmap.GetPixel(50, 20));
    }

    [Theory]
    [InlineData("MZ\u0090 pretend Windows program")]
    [InlineData("\u007fELF pretend Linux program")]
    [InlineData("PK\u0003\u0004 pretend zip archive")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>")]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("GIF89a pretend gif, which we do not accept")]
    [InlineData("")]
    public async Task Fake_images_are_never_opened(string contents)
    {
        // A worker path that does not exist proves the file never got that far.
        var sanitizer = new WorkerImageSanitizer(workerPath: "/does/not/exist");
        var file = new MemoryStream(Encoding.Latin1.GetBytes(contents));

        var error = await Assert.ThrowsAsync<ImageRejectedException>(
            () => sanitizer.SanitizeAsync(file, TestContext.Current.CancellationToken));

        Assert.Equal(ImageRejection.NotAnImage, error.Reason);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task A_program_hidden_behind_a_real_image_does_not_survive(SKEncodedImageFormat format)
    {
        var payload = Encoding.ASCII.GetBytes("MZ-HIDDEN-PROGRAM-");
        var clean = await Clean([.. TestImages.Make(format), .. payload]);

        Assert.Equal(-1, clean.Png.AsSpan().IndexOf(payload));
    }

    [Fact]
    public Task A_program_with_a_png_first_line_is_rejected() =>
        AssertRejected(ImageRejection.Damaged,
            [.. TestImages.Make(SKEncodedImageFormat.Png)[..33], .. Encoding.ASCII.GetBytes("MZ this is not picture data")]);

    [Theory]
    [InlineData(50_000, 10)]
    [InlineData(11_000, 11_000)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public Task Decompression_bombs_are_rejected_from_the_header(int width, int height) =>
        AssertRejected(ImageRejection.TooManyPixels, TestImages.PngClaiming(width, height));

    [Fact]
    public Task An_image_that_stops_early_is_rejected()
    {
        var png = TestImages.Make(SKEncodedImageFormat.Png, 400, 400);
        return AssertRejected(ImageRejection.Damaged, png[..(png.Length / 2)]);
    }

    [Fact]
    public async Task Oversized_files_are_dropped_part_way_through()
    {
        var endless = new EndlessStream();
        var sanitizer = new WorkerImageSanitizer(new ImageLimits { MaxFileBytes = 1_000_000 });

        var error = await Assert.ThrowsAsync<ImageRejectedException>(
            () => sanitizer.SanitizeAsync(endless, TestContext.Current.CancellationToken));

        Assert.Equal(ImageRejection.FileTooLarge, error.Reason);
        Assert.InRange(endless.BytesRead, 1_000_000, 1_200_000);
    }

    [Fact]
    public Task A_check_that_runs_too_long_is_stopped() =>
        // A big picture, as a small one can be done before the clock fires on a busy computer.
        AssertRejected(ImageRejection.TookTooLong, TestImages.Make(SKEncodedImageFormat.Png, 6000, 6000),
            new ImageLimits { Timeout = TimeSpan.FromMilliseconds(1) });

    [Fact]
    public Task A_check_that_uses_too_much_memory_is_stopped() =>
        AssertRejected(ImageRejection.UsedTooMuchMemory, TestImages.Make(SKEncodedImageFormat.Png, 6000, 6000),
            new ImageLimits { MaxWorkerMemoryBytes = 1 });

    [Fact]
    public async Task Cancelling_is_not_reported_as_a_bad_image()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new WorkerImageSanitizer().SanitizeAsync(new MemoryStream(TestImages.Make(SKEncodedImageFormat.Png)), cancelled.Token));
    }

    // Where the blue half ends up for each of the eight ways a photo can be stored.
    [Theory]
    [InlineData(1, "left")]
    [InlineData(2, "right")]
    [InlineData(3, "right")]
    [InlineData(4, "left")]
    [InlineData(5, "top")]
    [InlineData(6, "top")]
    [InlineData(7, "bottom")]
    [InlineData(8, "bottom")]
    public async Task Sideways_photos_are_turned_upright(byte orientation, string blueSide)
    {
        var clean = await Clean(TestImages.JpegWithOrientation(orientation));

        using var bitmap = SKBitmap.Decode(clean.Png);
        Assert.Equal(orientation < 5 ? (60, 40) : (40, 60), (bitmap.Width, bitmap.Height));
        var (x, y) = blueSide switch
        {
            "left" => (5, 20),
            "right" => (54, 20),
            "top" => (20, 5),
            _ => (20, 54),
        };
        AssertNear(SKColors.Blue, bitmap.GetPixel(x, y));
        AssertNear(SKColors.Red, bitmap.GetPixel(bitmap.Width - 1 - x, bitmap.Height - 1 - y));
    }

    private static void AssertNear(SKColor expected, SKColor actual) =>
        Assert.True(
            Math.Abs(expected.Red - actual.Red) < 12 && Math.Abs(expected.Green - actual.Green) < 12 &&
            Math.Abs(expected.Blue - actual.Blue) < 12, $"Expected about {expected}, got {actual}");

    private sealed class EndlessStream : Stream
    {
        public long BytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            BytesRead += count;
            return count;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

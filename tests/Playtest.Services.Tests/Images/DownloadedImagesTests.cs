using Playtest.Services.Images;
using Playtest.Services.Scryfall;
using SkiaSharp;

namespace Playtest.Services.Tests.Images;

public sealed class DownloadedImagesTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private string Put(char letter, int width, int height, bool isNew = false)
    {
        var key = new string(letter, 64);
        var path = Path.Combine(_folder.Path, key + ".png");
        File.WriteAllBytes(path, TestImages.Make(SKEncodedImageFormat.Png, width, height));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(isNew ? 1 : -1));
        return key;
    }

    [Fact]
    public async Task Downloads_and_drawn_frame_previews_from_before_are_found_once_and_nothing_else()
    {
        var (width, height) = FrameArt.PreviewSize;
        var frame = Put('a', width, height);
        Put('b', width + 1, height); // someone's own picture
        Put('c', width, height, isNew: true); // drawn since the app was opened
        var list = new FetchedImages(Path.Combine(_folder.Path, "fetched.txt"), new FileImageLibrary(_folder.Path, new WorkerImageSanitizer()), 1);
        await list.GetAsync("0123456789", fullSize: true, _ => Task.FromResult(new FetchedImages.Image(new string('d', 64), 5, 5)), TestContext.Current.CancellationToken);

        var images = new DownloadedImages([list], _folder.Path);
        Assert.Equal([frame, new string('d', 64)], images.TakeFromBefore().Order());
        Assert.Empty(images.TakeFromBefore());
        Assert.Empty(new DownloadedImages([], Path.Combine(_folder.Path, "none")).TakeFromBefore());
    }
}

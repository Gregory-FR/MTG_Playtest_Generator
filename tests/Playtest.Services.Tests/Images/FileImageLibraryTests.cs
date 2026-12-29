using System.Text;
using Playtest.Core.Images;
using Playtest.Services.Images;
using SkiaSharp;

namespace Playtest.Services.Tests.Images;

public sealed class FileImageLibraryTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FileImageLibrary _library;

    public FileImageLibraryTests() => _library = new FileImageLibrary(_folder.Path, new WorkerImageSanitizer());

    public void Dispose() => _folder.Dispose();

    private Task<string> Add(byte[] file) => _library.AddAsync(new MemoryStream(file), TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_same_art_is_stored_once()
    {
        var first = await Add(TestImages.Make(SKEncodedImageFormat.Png));
        var second = await Add(TestImages.Make(SKEncodedImageFormat.Png));

        Assert.Equal(first, second);
        Assert.True(_library.Contains(first));
        Assert.Single(_folder.Files);
        using var stored = _library.OpenRead(first);
        Assert.True(stored.Length > 0);
    }

    [Fact]
    public async Task A_removed_image_is_gone_and_can_be_added_again()
    {
        var key = await Add(TestImages.Make(SKEncodedImageFormat.Png));
        Assert.True(_library.Remove(key));
        Assert.False(_library.Contains(key));
        Assert.Empty(_folder.Files);
        Assert.True(_library.Remove(key)); // already gone is just as good
        Assert.Equal(key, await Add(TestImages.Make(SKEncodedImageFormat.Png)));
    }

    [Fact]
    public async Task A_rejected_file_leaves_nothing_on_disk()
    {
        await Assert.ThrowsAsync<ImageRejectedException>(() => Add(Encoding.ASCII.GetBytes("MZ not an image")));

        Assert.Empty(_folder.Files);
    }

    [Theory]
    [InlineData("../../secrets")]
    [InlineData("C:\\Windows\\win")]
    [InlineData("")]
    public void Only_our_own_keys_can_reach_a_file(string key)
    {
        Assert.False(_library.Contains(key));
        Assert.Throws<ArgumentException>(() => _library.OpenRead(key));
        Assert.Throws<ArgumentException>(() => _library.Remove(key));
    }
}

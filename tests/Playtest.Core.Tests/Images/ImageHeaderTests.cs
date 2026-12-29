using Playtest.Core.Images;

namespace Playtest.Core.Tests.Images;

public class ImageHeaderTests
{
    private static readonly byte[] Png =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 2, 1, 0, 0, 3, 0, 8, 6, 0, 0, 0, 1, 2, 3, 4];

    [Fact]
    public void A_library_picture_gives_its_size_however_long_it_is()
    {
        Assert.Equal(new ImageHeader(ImageKind.Png, 513, 768), ImageHeader.TryReadPng(new MemoryStream(Png)));
        Assert.Equal(new ImageHeader(ImageKind.Png, 513, 768), ImageHeader.TryReadPng(new MemoryStream([.. Png, .. new byte[500]])));
    }

    [Fact]
    public void Anything_else_gives_no_size()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xC0, 0, 8, 8, 0, 9, 0, 7, 0];
        Assert.NotNull(ImageHeader.TryRead(jpeg));
        Assert.Null(ImageHeader.TryReadPng(new MemoryStream(jpeg)));
        Assert.Null(ImageHeader.TryReadPng(new MemoryStream(Png[..^1])));
        Assert.Null(ImageHeader.TryReadPng(Stream.Null));
    }
}

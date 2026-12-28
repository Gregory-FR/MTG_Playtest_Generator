using System.Buffers.Binary;
using Playtest.Core.Images;

namespace Playtest.Core.Tests.Images;

public class PngDpiTests
{
    // Chunk contents don't matter here, only that they are carried over untouched.
    private static byte[] Png(params byte[][] chunks) =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. chunks.SelectMany(c => c)];

    private static byte[] Chunk(string type, params byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        return [.. length, .. System.Text.Encoding.ASCII.GetBytes(type), .. data, 9, 9, 9, 9];
    }

    private static readonly byte[] Header = Chunk("IHDR", 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0);

    [Fact]
    public void The_size_goes_straight_after_the_header_with_a_correct_checksum()
    {
        var result = PngDpi.Set(Png(Header, Chunk("IDAT", 1, 2), Chunk("IEND")), 72);

        // 72 DPI is 2835 dots per metre. The checksum was worked out separately with Python's zlib.
        byte[] size = [0, 0, 0, 9, (byte)'p', (byte)'H', (byte)'Y', (byte)'s', 0, 0, 0x0B, 0x13, 0, 0, 0x0B, 0x13, 1, 0x00, 0x9A, 0x9C, 0x18];
        Assert.Equal(Png(Header, size, Chunk("IDAT", 1, 2), Chunk("IEND")), result);
    }

    [Fact]
    public void An_existing_size_is_replaced()
    {
        var once = PngDpi.Set(Png(Header, Chunk("IDAT", 1), Chunk("IEND")), 800);
        Assert.Equal(once, PngDpi.Set(PngDpi.Set(once, 72), 800));
    }

    [Fact]
    public void Broken_files_are_refused()
    {
        Assert.Throws<ArgumentException>(() => PngDpi.Set("not a picture"u8, 300));
        var good = Png(Header, Chunk("IDAT", 1, 2, 3));
        Assert.Throws<ArgumentException>(() => PngDpi.Set(good.AsSpan(0, good.Length - 1), 300));
        Assert.Throws<ArgumentException>(() => PngDpi.Set(good.AsSpan(0, good.Length - 9), 300));
        byte[] huge = [.. Png(Header), 0xFF, 0xFF, 0xFF, 0xFF, .. "IDAT"u8, 0, 0, 0, 0];
        Assert.Throws<ArgumentException>(() => PngDpi.Set(huge, 300));
    }
}

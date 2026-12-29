using System.Buffers.Binary;

namespace Playtest.Core.Images;

public enum ImageKind { Png, Jpeg, WebP }

/// <summary>
/// What a file claims to be, read from its first bytes without opening it as an image.
/// The file name is never trusted.
/// </summary>
public readonly record struct ImageHeader(ImageKind Kind, int Width, int Height)
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Returns null for anything that is not a well-formed PNG, JPEG or WebP header.</summary>
    public static ImageHeader? TryRead(ReadOnlySpan<byte> file) =>
        ReadPng(file) ?? ReadJpeg(file) ?? ReadWebP(file);

    /// <summary>For the library's own pictures, which are all PNG and give their size in the first few bytes.</summary>
    public static ImageHeader? TryReadPng(Stream file)
    {
        Span<byte> start = stackalloc byte[64];
        return ReadPng(start[..file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)]);
    }

    private static ImageHeader? ReadPng(ReadOnlySpan<byte> f)
    {
        if (f.Length < 33 || !f.StartsWith(PngSignature) || !f[12..16].SequenceEqual("IHDR"u8))
            return null;
        if (BinaryPrimitives.ReadUInt32BigEndian(f[8..]) != 13)
            return null;
        return Make(ImageKind.Png,
            BinaryPrimitives.ReadUInt32BigEndian(f[16..]), BinaryPrimitives.ReadUInt32BigEndian(f[20..]));
    }

    private static ImageHeader? ReadJpeg(ReadOnlySpan<byte> f)
    {
        if (f.Length < 4 || f[0] != 0xFF || f[1] != 0xD8)
            return null;

        // Walk the segments until the frame header, which holds the dimensions.
        var i = 2;
        while (i + 4 <= f.Length)
        {
            if (f[i] != 0xFF) return null;
            var marker = f[i + 1];
            if (marker == 0xFF) { i++; continue; } // padding
            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xDA)) return null; // picture data before a frame header

            var length = BinaryPrimitives.ReadUInt16BigEndian(f[(i + 2)..]);
            if (length < 2) return null;

            var isFrame = marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);
            if (isFrame)
            {
                if (length < 8 || i + 9 > f.Length) return null;
                return Make(ImageKind.Jpeg,
                    BinaryPrimitives.ReadUInt16BigEndian(f[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(f[(i + 5)..]));
            }
            i += 2 + length;
        }
        return null;
    }

    private static ImageHeader? ReadWebP(ReadOnlySpan<byte> f)
    {
        if (f.Length < 30 || !f.StartsWith("RIFF"u8) || !f[8..12].SequenceEqual("WEBP"u8))
            return null;

        var chunk = f[12..16];
        if (chunk.SequenceEqual("VP8X"u8))
            return Make(ImageKind.WebP, 1u + UInt24(f[24..]), 1u + UInt24(f[27..]));
        if (chunk.SequenceEqual("VP8L"u8))
        {
            if (f[20] != 0x2F) return null;
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(f[21..]);
            return Make(ImageKind.WebP, (bits & 0x3FFF) + 1, ((bits >> 14) & 0x3FFF) + 1);
        }
        if (chunk.SequenceEqual("VP8 "u8))
        {
            if (f[23] != 0x9D || f[24] != 0x01 || f[25] != 0x2A) return null;
            return Make(ImageKind.WebP,
                BinaryPrimitives.ReadUInt16LittleEndian(f[26..]) & 0x3FFFu,
                BinaryPrimitives.ReadUInt16LittleEndian(f[28..]) & 0x3FFFu);
        }
        return null;
    }

    private static uint UInt24(ReadOnlySpan<byte> b) => (uint)(b[0] | b[1] << 8 | b[2] << 16);

    private static ImageHeader? Make(ImageKind kind, uint width, uint height) =>
        width is 0 or > int.MaxValue || height is 0 or > int.MaxValue
            ? null
            : new ImageHeader(kind, (int)width, (int)height);
}

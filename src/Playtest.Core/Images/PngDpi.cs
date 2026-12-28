using System.Buffers.Binary;

namespace Playtest.Core.Images;

/// <summary>Records the printed size inside a PNG, which the drawing library leaves out.</summary>
public static class PngDpi
{
    private const int SignatureLength = 8;
    private const int HeaderChunkLength = 25; // the first chunk, always 13 bytes of data
    private const int ChunkOverhead = 12;     // length, type and checksum

    /// <summary>The same picture with its dots per inch set, replacing any it already had.</summary>
    public static byte[] Set(ReadOnlySpan<byte> png, double dpi)
    {
        if (ImageHeader.TryRead(png) is not { Kind: ImageKind.Png })
            throw new ArgumentException("That is not a PNG.", nameof(png));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);

        using var result = new MemoryStream(png.Length + 21);
        var at = SignatureLength + HeaderChunkLength;
        result.Write(png[..at]);
        WriteSize(result, dpi); // must come before the picture data

        while (at < png.Length)
        {
            if (png.Length - at < ChunkOverhead)
                throw new ArgumentException("That PNG is cut short.", nameof(png));
            var length = (long)BinaryPrimitives.ReadUInt32BigEndian(png[at..]) + ChunkOverhead;
            if (length > png.Length - at)
                throw new ArgumentException("That PNG is cut short.", nameof(png));
            var chunk = png.Slice(at, (int)length);
            if (!chunk[4..8].SequenceEqual("pHYs"u8))
                result.Write(chunk);
            at += (int)length;
        }
        return result.ToArray();
    }

    private static void WriteSize(Stream to, double dpi)
    {
        Span<byte> chunk = stackalloc byte[ChunkOverhead + 9];
        var dotsPerMetre = (uint)Math.Round(dpi / 0.0254);
        BinaryPrimitives.WriteUInt32BigEndian(chunk, 9);
        "pHYs"u8.CopyTo(chunk[4..]);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[8..], dotsPerMetre);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[12..], dotsPerMetre);
        chunk[16] = 1; // the unit is metres
        BinaryPrimitives.WriteUInt32BigEndian(chunk[17..], Crc32(chunk[4..17]));
        to.Write(chunk);
    }

    /// <summary>The checksum the PNG standard asks for on every chunk.</summary>
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }
}

namespace Playtest.Services.Storage;

internal static class CappedRead
{
    /// <summary>Reads everything into memory, or returns null as soon as it turns out longer than allowed.</summary>
    public static async Task<byte[]?> ReadAtMostAsync(this Stream source, long maxBytes, CancellationToken cancel)
    {
        using var copy = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, cancel)) > 0)
        {
            if (copy.Length + read > maxBytes) return null;
            copy.Write(chunk, 0, read);
        }
        return copy.ToArray();
    }
}

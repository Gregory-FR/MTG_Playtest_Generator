namespace Playtest.Services;

internal static class SafeFile
{
    /// <summary>
    /// How long to wait before each further try. Windows won't replace or rename a file while something has it
    /// open, such as a virus scanner looking at what was just written, and that is usually over in a moment.
    /// </summary>
    private static readonly int[] TryAgainAfterMs = [50, 150, 400, 1000];

    /// <summary>Writes to a temporary file first, so a crash part-way never leaves a broken file behind.</summary>
    public static Task WriteAsync(string path, ReadOnlyMemory<byte> contents, CancellationToken cancel = default) =>
        WriteAsync(path, contents, isSameForever: false, (from, to) => File.Move(from, to, overwrite: true), cancel);

    /// <summary>
    /// For files named after their contents. If someone else has just written the same one, it is left alone:
    /// it may already be in use, and Windows would refuse to replace it.
    /// </summary>
    public static Task WriteOnceAsync(string path, ReadOnlyMemory<byte> contents, CancellationToken cancel = default) =>
        WriteAsync(path, contents, isSameForever: true, (from, to) => File.Move(from, to, overwrite: false), cancel);

    internal static async Task WriteAsync(string path, ReadOnlyMemory<byte> contents, bool isSameForever, Action<string, string> move, CancellationToken cancel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                await file.WriteAsync(contents, cancel);
                file.Flush(flushToDisk: true);
            }
            for (var tries = 0; ; tries++)
            {
                try
                {
                    move(temporary, path);
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (isSameForever && File.Exists(path)) return;
                    if (tries == TryAgainAfterMs.Length) throw;
                }
                await Task.Delay(TryAgainAfterMs[tries], cancel);
            }
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // must not hide how the writing itself went
        }
    }
}

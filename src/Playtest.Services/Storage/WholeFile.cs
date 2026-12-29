namespace Playtest.Services.Storage;

/// <summary>Writes files that appear complete or not at all.</summary>
public static class WholeFile
{
    // Windows won't replace or rename a file that something has open, such as a virus scanner, usually for a moment only.
    private static readonly int[] TryAgainAfterMs = [50, 150, 400, 1000];

    public static Task WriteAsync(string path, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default) =>
        WriteAsync(path, write, isSameForever: false, (from, to) => File.Move(from, to, overwrite: true), cancel);

    internal static Task WriteAsync(string path, ReadOnlyMemory<byte> contents, CancellationToken cancel = default) =>
        WriteAsync(path, (file, stop) => file.WriteAsync(contents, stop).AsTask(), cancel);

    /// <summary>
    /// For files named after their contents. One that is already there is left alone: it may be in use,
    /// and Windows would refuse to replace it.
    /// </summary>
    internal static Task WriteOnceAsync(string path, ReadOnlyMemory<byte> contents, CancellationToken cancel = default) =>
        WriteAsync(path, (file, stop) => file.WriteAsync(contents, stop).AsTask(), isSameForever: true, (from, to) => File.Move(from, to, overwrite: false), cancel);

    internal static async Task WriteAsync(
        string path, Func<Stream, CancellationToken, Task> write, bool isSameForever, Action<string, string> move, CancellationToken cancel)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                await write(file, cancel);
                file.Flush(flushToDisk: true);
            }
            for (var tries = 0; ; tries++)
            {
                cancel.ThrowIfCancellationRequested();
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
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // must not hide how the writing went
        }
    }
}

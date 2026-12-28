using System.Diagnostics;
using System.Globalization;
using Playtest.Core.Images;

namespace Playtest.Services.Images;

/// <summary>
/// Checks an untrusted image, then has a separate process redraw it under time and memory limits.
/// The original is held in memory only and never written to disk.
/// </summary>
public sealed class WorkerImageSanitizer(ImageLimits? limits = null, string? workerPath = null) : IImageSanitizer
{
    private static readonly TimeSpan MemoryCheckInterval = TimeSpan.FromMilliseconds(25);

    private readonly ImageLimits _limits = limits ?? ImageLimits.Default;
    private readonly string _workerPath = workerPath ?? DefaultWorkerPath;

    public static string DefaultWorkerPath { get; } = Path.Combine(
        AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Playtest.ImageWorker.exe" : "Playtest.ImageWorker");

    public async Task<CleanImage> SanitizeAsync(Stream untrusted, CancellationToken cancel = default)
    {
        var bytes = await ReadCappedAsync(untrusted, cancel);

        var header = ImageHeader.TryRead(bytes) ?? throw new ImageRejectedException(ImageRejection.NotAnImage);
        if (!_limits.Allows(header.Width, header.Height))
            throw new ImageRejectedException(ImageRejection.TooManyPixels);

        var png = await RedrawAsync(bytes, cancel);

        // The worker handled hostile input, so its answer is checked too.
        if (ImageHeader.TryRead(png) is not { Kind: ImageKind.Png } clean || !_limits.Allows(clean.Width, clean.Height))
            throw new ImageRejectedException(ImageRejection.Damaged);
        return new CleanImage(png, clean.Width, clean.Height);
    }

    private async Task<byte[]> ReadCappedAsync(Stream source, CancellationToken cancel)
    {
        using var copy = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, cancel)) > 0)
        {
            if (copy.Length + read > _limits.MaxFileBytes)
                throw new ImageRejectedException(ImageRejection.FileTooLarge);
            copy.Write(chunk, 0, read);
        }
        return copy.ToArray();
    }

    private async Task<byte[]> RedrawAsync(byte[] bytes, CancellationToken cancel)
    {
        var start = new ProcessStartInfo(_workerPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(_limits.MaxSidePixels.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(_limits.MaxPixels.ToString(CultureInfo.InvariantCulture));

        using var worker = Process.Start(start) ?? throw new InvalidOperationException("The image checker did not start.");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stop.CancelAfter(_limits.Timeout);
        try
        {
            var output = ReadOutputAsync(worker, stop.Token);
            var memory = WatchMemoryAsync(worker, stop.Token);
            var input = SendAsync(worker, bytes, stop.Token);

            await worker.WaitForExitAsync(stop.Token);
            if (await memory)
                throw new ImageRejectedException(ImageRejection.UsedTooMuchMemory);
            await input;
            var png = await output;

            return worker.ExitCode switch
            {
                0 => png,
                2 => throw new ImageRejectedException(ImageRejection.NotAnImage),
                3 => throw new ImageRejectedException(ImageRejection.TooManyPixels),
                _ => throw new ImageRejectedException(ImageRejection.Damaged),
            };
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new ImageRejectedException(ImageRejection.TookTooLong);
        }
        finally
        {
            Kill(worker);
        }
    }

    private static async Task SendAsync(Process worker, byte[] bytes, CancellationToken cancel)
    {
        try
        {
            await using var input = worker.StandardInput.BaseStream;
            await input.WriteAsync(bytes, cancel);
        }
        catch (IOException)
        {
            // The worker stopped before reading everything. Its exit code says why.
        }
    }

    private static async Task<byte[]> ReadOutputAsync(Process worker, CancellationToken cancel)
    {
        using var result = new MemoryStream();
        await worker.StandardOutput.BaseStream.CopyToAsync(result, cancel);
        return result.ToArray();
    }

    /// <summary>Returns true if the worker had to be stopped for using too much memory.</summary>
    private async Task<bool> WatchMemoryAsync(Process worker, CancellationToken cancel)
    {
        try
        {
            while (!worker.HasExited)
            {
                worker.Refresh();
                if (worker.WorkingSet64 > _limits.MaxWorkerMemoryBytes)
                {
                    Kill(worker);
                    return true;
                }
                await Task.Delay(MemoryCheckInterval, cancel);
            }
        }
        catch (InvalidOperationException)
        {
            // The worker finished between the two checks.
        }
        return false;
    }

    private static void Kill(Process worker)
    {
        try { worker.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { } // already finished
    }
}

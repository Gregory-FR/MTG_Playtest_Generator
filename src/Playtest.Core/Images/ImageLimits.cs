namespace Playtest.Core.Images;

/// <summary>Caps applied to every image before and while it is opened.</summary>
public sealed record ImageLimits
{
    public long MaxFileBytes { get; init; } = 100L * 1024 * 1024;
    public int MaxSidePixels { get; init; } = 12_000;
    public long MaxPixels { get; init; } = 80_000_000;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
    public long MaxWorkerMemoryBytes { get; init; } = 1536L * 1024 * 1024;

    public static ImageLimits Default { get; } = new();

    public bool Allows(int width, int height) =>
        width > 0 && height > 0 &&
        width <= MaxSidePixels && height <= MaxSidePixels &&
        (long)width * height <= MaxPixels;
}

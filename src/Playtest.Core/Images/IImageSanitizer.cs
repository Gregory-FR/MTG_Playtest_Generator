namespace Playtest.Core.Images;

public enum ImageRejection { NotAnImage, FileTooLarge, TooManyPixels, Damaged, TookTooLong, UsedTooMuchMemory }

/// <summary>The message is shown to the person.</summary>
public sealed class ImageRejectedException(ImageRejection reason) : Exception(Describe(reason))
{
    public ImageRejection Reason { get; } = reason;

    private static string Describe(ImageRejection reason) => reason switch
    {
        ImageRejection.NotAnImage => "This file isn't a PNG, JPEG or WebP image, so it was not opened.",
        ImageRejection.FileTooLarge => "This file is too large to be card art, so it was not opened.",
        ImageRejection.TooManyPixels => "This image has far more pixels than a card needs, so it was not opened.",
        ImageRejection.Damaged => "This image is damaged or incomplete.",
        ImageRejection.TookTooLong => "This image took too long to check, so it was stopped.",
        ImageRejection.UsedTooMuchMemory => "This image needed too much memory to check, so it was stopped.",
        _ => "This image failed the safety checks.",
    };
}

/// <summary>Written by our own code from the original's pixels. Nothing else from it survives.</summary>
public sealed record CleanImage(byte[] Png, int Width, int Height);

public interface IImageSanitizer
{
    /// <exception cref="ImageRejectedException">The file failed a safety check.</exception>
    Task<CleanImage> SanitizeAsync(Stream untrusted, CancellationToken cancel = default);
}

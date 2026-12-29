namespace Playtest.Core.Images;

/// <summary>Knows which images in the library were downloaded or drawn by the app, and so could be again.</summary>
public interface IDownloadedImages
{
    /// <summary>
    /// The keys of all such images from the other times the app was open. Only the first caller gets them,
    /// because after that some may be in use in a way that isn't saved yet.
    /// </summary>
    IReadOnlyCollection<string> TakeFromBefore();
}

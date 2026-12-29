namespace Playtest.Core.Images;

/// <summary>Images the app downloaded or drew, and so could get again.</summary>
public interface IDownloadedImages
{
    /// <summary>Those from earlier runs. Only the first call gets them, as later some may be in use in a way that isn't saved yet.</summary>
    IReadOnlyCollection<string> TakeFromBefore();
}

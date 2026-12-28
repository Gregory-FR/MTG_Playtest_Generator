namespace Playtest.Core.Images;

/// <summary>The app's own folder of checked images. Art stays here even if its source goes offline.</summary>
public interface IImageLibrary
{
    /// <summary>Checks an image, stores the clean copy and returns its key.</summary>
    /// <exception cref="ImageRejectedException">The file failed a safety check. Nothing is stored.</exception>
    Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default);

    bool Contains(string key);

    Stream OpenRead(string key);
}

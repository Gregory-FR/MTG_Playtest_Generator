using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Playtest.Core.Images;
using Playtest.Services.Storage;

namespace Playtest.Services.Images;

/// <summary>Stores checked images by the hash of their contents, so the same art is never kept twice.</summary>
public sealed partial class FileImageLibrary(string folder, IImageSanitizer sanitizer) : IImageLibrary
{
    public async Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default)
    {
        var image = await sanitizer.SanitizeAsync(untrusted, cancel);
        var key = Convert.ToHexStringLower(SHA256.HashData(image.Png));
        var path = PathFor(key);
        if (!File.Exists(path))
            await WholeFile.WriteOnceAsync(path, image.Png, cancel);
        return key;
    }

    public bool Contains(string key) => KeyPattern().IsMatch(key) && File.Exists(PathFor(key));

    public Stream OpenRead(string key) => File.OpenRead(PathFor(key));

    public bool Remove(string key)
    {
        try
        {
            File.Delete(PathFor(key));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Keys can arrive in a project file from someone else, so only our own hash format becomes a path.
    private string PathFor(string key) => KeyPattern().IsMatch(key)
        ? Path.Combine(folder, key + ".png")
        : throw new ArgumentException("That is not an image key.", nameof(key));

    [GeneratedRegex(@"\A[0-9a-f]{64}\z")]
    private static partial Regex KeyPattern();
}

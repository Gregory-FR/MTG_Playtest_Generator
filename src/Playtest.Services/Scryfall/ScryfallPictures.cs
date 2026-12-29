using System.Security.Cryptography;
using System.Text;
using Playtest.Core.Images;
using Playtest.Services.Images;
using Playtest.Services.Web;

namespace Playtest.Services.Scryfall;

/// <summary>
/// Fetches Scryfall's pictures into the library, a few at a time. Each address is only ever fetched once,
/// even after a restart, for as long as its picture is still in the library.
/// </summary>
/// <param name="web">May contact only <see cref="ScryfallArt.ImageHost"/>.</param>
/// <param name="fetched">A file of its own, not shared with the Drives.</param>
public sealed class ScryfallPictures(AllowedHttp web, IImageLibrary library, FetchedImages fetched)
{
    private const long MaxBytes = 30 * 1024 * 1024;

    /// <returns>The picture's key in the library.</returns>
    public async Task<string> GetAsync(Uri address, CancellationToken cancel)
    {
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address.AbsoluteUri)));
        var image = await fetched.GetAsync(id, fullSize: true, async stop =>
        {
            using var response = await web.GetAsync(address, stop);
            var file = await WebBody.ReadAsync(response, "Scryfall", MaxBytes, stop) ?? throw new ImageRejectedException(ImageRejection.FileTooLarge);
            var key = await library.AddAsync(new MemoryStream(file), stop);
            var header = ImageHeader.TryRead(file) ?? throw new ImageRejectedException(ImageRejection.NotAnImage);
            return new FetchedImages.Image(key, header.Width, header.Height);
        }, cancel);
        return image.LibraryKey;
    }
}

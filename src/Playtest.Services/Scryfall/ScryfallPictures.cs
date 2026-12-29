using System.Security.Cryptography;
using System.Text;
using Playtest.Core.Images;
using Playtest.Services.Images;
using Playtest.Services.Http;

namespace Playtest.Services.Scryfall;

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
            return await library.AddAsync(new MemoryStream(file), stop);
        }, cancel);
        return image.LibraryKey;
    }
}

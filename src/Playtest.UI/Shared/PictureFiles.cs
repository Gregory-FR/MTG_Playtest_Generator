using Microsoft.AspNetCore.Components.Forms;
using Playtest.Core.Images;

namespace Playtest.UI.Shared;

internal static class PictureFiles
{
    public static Stream OpenPicture(this IBrowserFile file, CancellationToken cancel) => file.Size > ImageLimits.Default.MaxFileBytes
        ? throw new ImageRejectedException(ImageRejection.FileTooLarge)
        : file.OpenReadStream(ImageLimits.Default.MaxFileBytes, cancel);
}

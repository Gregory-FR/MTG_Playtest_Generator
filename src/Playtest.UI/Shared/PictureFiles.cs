using Microsoft.AspNetCore.Components.Forms;
using Playtest.Core.Images;

namespace Playtest.UI.Shared;

internal static class PictureFiles
{
    /// <summary>Opens a picture the person chose, unless it is too large to take.</summary>
    public static Stream OpenPicture(this IBrowserFile file, CancellationToken cancel) => file.Size > ImageLimits.Default.MaxFileBytes
        ? throw new ImageRejectedException(ImageRejection.FileTooLarge)
        : file.OpenReadStream(ImageLimits.Default.MaxFileBytes, cancel);
}

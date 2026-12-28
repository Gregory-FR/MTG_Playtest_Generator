using Playtest.Core.Storage;

namespace Playtest.Preview;

/// <summary>A browser can't show a folder window, so the preview always uses its own Exports folder.</summary>
internal sealed class PreviewFolderPicker(string dataFolder) : IFolderPicker
{
    public Task<string?> PickAsync(string title, CancellationToken cancel = default)
    {
        var folder = Path.GetFullPath(Path.Combine(dataFolder, "Exports"));
        Directory.CreateDirectory(folder);
        return Task.FromResult<string?>(folder);
    }
}

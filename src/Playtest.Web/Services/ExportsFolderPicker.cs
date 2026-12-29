using Playtest.Core.Storage;

namespace Playtest.Web.Services;

/// <summary>A browser can't show a folder window, so files always go into the Exports folder.</summary>
internal sealed class ExportsFolderPicker(string dataFolder) : IFolderPicker
{
    public Task<string?> PickAsync(string title, CancellationToken cancel = default)
    {
        var folder = Path.GetFullPath(Path.Combine(dataFolder, "Exports"));
        Directory.CreateDirectory(folder);
        return Task.FromResult<string?>(folder);
    }
}

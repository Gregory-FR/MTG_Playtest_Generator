using Playtest.Core.Storage;
using Playtest.Services.Storage;

namespace Playtest.Web.Services;

/// <summary>A browser page can't open a save window, so files go straight into one folder.</summary>
internal sealed class ExportsFolderSaver(string folder) : IFileSaver
{
    public async Task<bool> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default)
    {
        await WholeFile.WriteAsync(Path.Combine(folder, Path.GetFileName(suggestedName)), write, cancel);
        return true;
    }
}

using System.IO;
using System.Windows;
using Microsoft.Win32;
using Playtest.Core.Storage;
using Playtest.Services.Storage;

namespace Playtest.Desktop.Services;

internal sealed class DialogFileSaver(Window owner) : IFileSaver
{
    public async Task<SavedCopy?> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default)
    {
        // Queued, because the page is still handling the click.
        if (await owner.Dispatcher.InvokeAsync(() => ChoosePath(suggestedName)) is not { } path)
            return null;
        await Task.Run(() => WholeFile.WriteAsync(path, write, cancel), cancel);
        return new SavedCopy(path);
    }

    private string? ChoosePath(string suggestedName)
    {
        var extension = Path.GetExtension(suggestedName);
        var dialog = new SaveFileDialog
        {
            FileName = suggestedName,
            DefaultExt = extension,
            Filter = $"{extension.TrimStart('.').ToUpperInvariant()} file|*{extension}",
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }
}

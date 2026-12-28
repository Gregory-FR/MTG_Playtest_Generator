using System.IO;
using System.Windows;
using Microsoft.Win32;
using Playtest.Core.Storage;
using Playtest.Services.Storage;

namespace Playtest.Desktop;

/// <summary>Asks where to save with the usual Windows window.</summary>
internal sealed class DialogFileSaver : IFileSaver
{
    public async Task<bool> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default)
    {
        // Queued rather than opened at once, because the page is still in the middle of handling the click.
        if (await Application.Current.Dispatcher.InvokeAsync(() => ChoosePath(suggestedName)) is not { } path)
            return false;
        await Task.Run(() => WholeFile.WriteAsync(path, write, cancel), cancel);
        return true;
    }

    private static string? ChoosePath(string suggestedName)
    {
        var extension = Path.GetExtension(suggestedName);
        var dialog = new SaveFileDialog
        {
            FileName = suggestedName,
            DefaultExt = extension,
            Filter = $"{extension.TrimStart('.').ToUpperInvariant()} file|*{extension}",
        };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }
}

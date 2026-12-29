using System.Windows;
using Microsoft.Win32;
using Playtest.Core.Storage;

namespace Playtest.Desktop.Services;

/// <summary>Windows' own folder window, in front of the app.</summary>
internal sealed class WindowsFolderPicker(Window owner) : IFolderPicker
{
    public async Task<string?> PickAsync(string title, CancellationToken cancel = default) =>
        await owner.Dispatcher.InvokeAsync(() =>
        {
            var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
            return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
        }, System.Windows.Threading.DispatcherPriority.Normal, cancel);
}

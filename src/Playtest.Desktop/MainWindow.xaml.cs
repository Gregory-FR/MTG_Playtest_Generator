using System.IO;
using System.Windows;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using Playtest.Core.Export;
using Playtest.Core.Storage;
using Playtest.Desktop.Services;
using Playtest.Services;
using Playtest.UI;

namespace Playtest.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
        services.AddPlaytest(App.DataFolder);
        services.AddPlaytestUi();
        services.AddSingleton<IFolderPicker>(new WindowsFolderPicker(this));
        services.AddSingleton<IFileSaver>(new DialogFileSaver(this));
        Web.Services = services.BuildServiceProvider();

        Web.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = Path.Combine(App.DataFolder, "WebView");
        Web.BlazorWebViewInitialized += (_, e) => LockDown(e.WebView.CoreWebView2);
        Web.UrlLoading += (_, e) =>
        {
            // Only our own pages may open. The pages we link to go to the person's own browser.
            if (MpcOrder.Links.Any(l => l.Address == e.Url.AbsoluteUri))
                e.UrlLoadingStrategy = UrlLoadingStrategy.OpenExternally;
            else if (e.UrlLoadingStrategy != UrlLoadingStrategy.OpenInWebView)
                e.UrlLoadingStrategy = UrlLoadingStrategy.CancelLoad;
        };
    }

    private static void LockDown(CoreWebView2 browser)
    {
        browser.Settings.AreDefaultContextMenusEnabled = false;
        browser.Settings.IsPasswordAutosaveEnabled = false;
        browser.Settings.IsGeneralAutofillEnabled = false;
        browser.NewWindowRequested += (_, e) => e.Handled = true;
        browser.DownloadStarting += (_, e) => e.Cancel = true;
        // Ctrl+I reads the copied text. Nothing else may ask for anything.
        browser.PermissionRequested += (_, e) => e.State = e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && e.IsUserInitiated
            ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
    }
}

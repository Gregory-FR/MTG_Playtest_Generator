using System.IO;
using System.Windows;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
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
            // The window shows our own pages and nothing else.
            if (e.UrlLoadingStrategy != UrlLoadingStrategy.OpenInWebView)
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
        // Only Ctrl+I asks for anything: the text that was copied.
        browser.PermissionRequested += (_, e) => e.State = e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && e.IsUserInitiated
            ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
    }
}

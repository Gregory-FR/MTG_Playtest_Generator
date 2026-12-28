using System.IO;
using System.Windows;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Services.Storage;
using Playtest.UI;

namespace Playtest.Desktop;

public partial class MainWindow : Window
{
    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MTG Playtest Generator");

    public MainWindow()
    {
        InitializeComponent();

        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
        services.AddSingleton<IProjectStore>(new JsonProjectStore(DataFolder));
        services.AddSingleton<ISettingsStore>(new JsonSettingsStore(DataFolder));
        services.AddScoped<Workspace>();
        Web.Services = services.BuildServiceProvider();

        Web.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = Path.Combine(DataFolder, "WebView");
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
        browser.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
    }
}

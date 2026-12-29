using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Playtest.Desktop;

public partial class App : Application
{
    internal static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MTG Playtest Generator");

    private const string Title = "MTG Playtest Generator";
    private Mutex? _onlyOne;
    private bool _isFailing;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Without these, a problem would close the app without a word.
        DispatcherUnhandledException += (_, problem) =>
        {
            problem.Handled = true;
            Fail(problem.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, problem) => Fail(problem.ExceptionObject);

        base.OnStartup(e);

        // Two copies running at once would overwrite each other's unsaved work.
        _onlyOne = new Mutex(initiallyOwned: true, @"Local\MtgPlaytestGenerator", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("MTG Playtest Generator is already open.", Title);
            Shutdown();
            return;
        }

        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("This app needs Microsoft's WebView2 Runtime, which isn't on this PC. Install it from Microsoft, then open the app again.", Title);
            Shutdown(1);
            return;
        }
        new MainWindow().Show();
    }

    private void Fail(object problem)
    {
        if (_isFailing) return; // one problem often sets off more
        _isFailing = true;

        var file = Path.Combine(DataFolder, "last-error.txt");
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.WriteAllText(file, $"{DateTimeOffset.Now:u}\n{problem}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            file = "(it couldn't be saved)";
        }

        var summary = problem is Exception { } known ? $"{known.GetBaseException().GetType().Name}: {known.GetBaseException().Message}" : problem.ToString();
        MessageBox.Show($"The app ran into a problem and has to close.\n\n{summary}\n\nThe details are in:\n{file}", Title, MessageBoxButton.OK, MessageBoxImage.Error);
        Environment.Exit(1);
    }
}

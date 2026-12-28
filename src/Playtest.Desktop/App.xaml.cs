using System.Windows;

namespace Playtest.Desktop;

public partial class App : Application
{
    private Mutex? _onlyOne;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Two copies running at once would overwrite each other's unsaved work.
        _onlyOne = new Mutex(initiallyOwned: true, @"Local\MtgPlaytestGenerator", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("MTG Playtest Generator is already open.", "MTG Playtest Generator");
            Shutdown();
            return;
        }
        new MainWindow().Show();
    }
}

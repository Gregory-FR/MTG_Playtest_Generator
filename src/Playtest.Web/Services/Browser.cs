using System.Diagnostics;

namespace Playtest.Web.Services;

internal static class Browser
{
    /// <summary>True after a second double-click, for example.</summary>
    public static async Task<bool> HasAppAsync(string address)
    {
        using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            return (await web.GetStringAsync(address)).Contains("MTG Playtest Generator", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    public static void Open(string address)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            Console.WriteLine($"Open {address} in your browser.");
        }
    }
}

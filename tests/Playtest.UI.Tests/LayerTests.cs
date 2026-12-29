using System.Text.RegularExpressions;

namespace Playtest.UI.Tests;

/// <summary>What lies above what on screen. Something covered can't be clicked, which no other test here would notice.</summary>
public sealed class LayerTests
{
    private static readonly string Styles = string.Join('\n', Directory.EnumerateFiles(Path.Combine(AssetTests.Repository, "src/Playtest.UI"), "*.css", SearchOption.AllDirectories)
        .Where(f => !f.Replace('\\', '/').Contains("/obj/") && !f.Replace('\\', '/').Contains("/bin/")).Select(File.ReadAllText));

    /// <summary>Whichever stylesheet it is in, a layer is only given once.</summary>
    private static int Layer(string rule) =>
        int.Parse(Assert.Single(Regex.Matches(Styles, $@"^{Regex.Escape(rule)} \{{[^}}]*z-index: (\d+)", RegexOptions.Multiline)).Groups[1].Value);

    [Fact]
    public void A_menu_lies_above_the_sheet_that_closes_it()
    {
        Assert.True(Layer(".menu-items") > Layer(".menu-shade"));
        Assert.DoesNotMatch(@"\.card-menu \{[^}]*z-index", Styles);
    }

    // On one level the later one is on top: each window above its own backdrop, and a second backdrop above the first window.
    [Fact]
    public void A_question_over_a_window_keeps_clicks_away_from_it() => Assert.Equal(Layer(".backdrop"), Layer(".dialog"));

    [Fact]
    public void Turning_cards_pass_under_the_bars_and_the_suggested_names_over_them()
    {
        Assert.True(Layer(".save-state, .zoom") > Layer(".flip-stage"));
        Assert.True(Layer(".names") > Layer(".save-state, .zoom"));
    }
}

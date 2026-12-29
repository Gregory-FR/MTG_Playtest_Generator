using System.Text.RegularExpressions;

namespace Playtest.UI.Tests;

/// <summary>What lies above what on screen. Something covered can't be clicked, which no other test here would notice.</summary>
public sealed class LayerTests
{
    private static string Css(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));

    private static int Layer(string rule, string file = "app.css") =>
        int.Parse(Regex.Match(Css(file), $@"^{Regex.Escape(rule)} \{{[^}}]*z-index: (\d+)", RegexOptions.Multiline).Groups[1].Value);

    [Fact]
    public void A_menu_lies_above_the_sheet_that_closes_it()
    {
        Assert.True(Layer(".menu-items") > Layer(".menu-shade"));
        Assert.DoesNotMatch(@"\.card-menu \{[^}]*z-index", Css("app.css"));
    }

    // On one level the later one is on top: each window above its own backdrop, and a second backdrop above the first window.
    [Fact]
    public void A_question_over_a_window_keeps_clicks_away_from_it() => Assert.Equal(Layer(".backdrop"), Layer(".dialog"));

    [Fact]
    public void Turning_cards_pass_under_the_bars_and_the_suggested_names_over_them()
    {
        Assert.True(Layer(".save-state, .zoom") > Layer(".flip-stage", "flip.css"));
        Assert.True(Layer(".names") > Layer(".save-state, .zoom"));
    }
}

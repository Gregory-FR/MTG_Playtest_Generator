using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Playtest.Core.Layout;

namespace Playtest.Core.Export;

/// <summary>What MakePlayingCards accepts, and how to place an order there by hand.</summary>
public static class MpcOrder
{
    public const int MaxCards = 612;
    public const int DefaultDpi = 800;

    public static ImmutableArray<int> DpiChoices { get; } = [300, 600, 800];

    public static CardFormat Card => CardFormat.Standard;

    public static int OrdersNeeded(int cards) => (cards + MaxCards - 1) / MaxCards;

    public static (int Width, int Height) PixelSize(int dpi) => (
        ArtGeometry.Pixels(Card.WidthMm + 2 * ArtGeometry.MpcBleedMm, dpi),
        ArtGeometry.Pixels(Card.HeightMm + 2 * ArtGeometry.MpcBleedMm, dpi));

    // The site's exact button wording hasn't been confirmed, so the text says it may differ.
    public static ImmutableArray<string> Steps(int cards) =>
    [
        "On the MakePlayingCards website, start a new order for Custom Game Cards, 63 x 88 mm.",
        Invariant($"Choose the smallest deck size that holds {cards}, and enter {cards} as the exact number of cards."),
        "Choose a card stock. Many players use S30, but that is only a common choice, not advice from MakePlayingCards.",
        "For the fronts, choose \"Different images\" and upload every picture in the Fronts folder.",
        "For the backs, choose \"Same image\" and upload the one picture in the Back folder.",
        "Look through the whole preview before you order. Check that every card is there and nothing important is too close to an edge.",
    ];

    public const string WordingNote = "The buttons on the website may be worded a little differently.";

    public const string BackNote =
        "MakePlayingCards often refuses orders with the real Magic card back. If yours is refused, choose another back and export again.";

    public static string Checklist(
        string projectName, int cards, int dpi, IReadOnlyList<MpcProblem> problems, int part = 1, int parts = 1)
    {
        var (width, height) = PixelSize(dpi);
        var text = new StringBuilder();
        Line($"{projectName}: MakePlayingCards checklist");
        if (parts > 1)
            Line(Invariant($"Part {part} of {parts}. Each part is a separate order."));
        Line();
        Line(Invariant($"Number of cards: {cards}"));
        Line(Invariant($"Card size: {Card.WidthMm} x {Card.HeightMm} mm"));
        Line(Invariant($"Pictures: {width} x {height} pixels at {dpi} DPI, with 1/8 inch of bleed on every side"));
        Line();
        Line("STEPS");
        var steps = Steps(cards);
        for (var i = 0; i < steps.Length; i++)
            Line(Invariant($"{i + 1}. {steps[i]}"));
        Line(WordingNote);
        Line();
        Line("CARDS TO CHECK");
        if (problems.Count == 0)
            Line("Every card had its full-size art when these files were made.");
        foreach (var problem in problems)
            Line(Invariant($"- {problem.Count} x {problem.Name}: {problem.Describe()}"));
        Line();
        Line("CARD BACK");
        Line(BackNote);
        return text.ToString();

        void Line(string line = "") => text.Append(line).Append("\r\n"); // so older Notepads show it properly
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

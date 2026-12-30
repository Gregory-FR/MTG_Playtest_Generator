using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Playtest.Core.Layout;

namespace Playtest.Core.Export;

public static class MpcOrder
{
    public const int MaxCards = 612;

    /// <summary>The website asks for 300 or more. This is as sharp as our art gets.</summary>
    public const int Dpi = 800;

    /// <summary>The deck sizes on the website, which the price goes by. Checked in December 2026.</summary>
    public static ImmutableArray<int> DeckSizes { get; } = [18, 36, 55, 72, 90, 108, 126, 144, 162, 180, 198, 216, 234, 396, 504, MaxCards];

    public const string Address = "https://www.makeplayingcards.com/design/custom-blank-card.html";

    public static CardFormat Card => CardFormat.Standard;

    public static int OrdersNeeded(int cards) => (cards + MaxCards - 1) / MaxCards;

    public static int DeckSizeFor(int cards) => DeckSizes.First(size => size >= cards);

    public static (int Width, int Height) PixelSize => Card.PixelSize(ArtGeometry.MpcBleedMm, Dpi);

    // Followed on the website in December 2026 with a real export, up to its preview page.
    /// <param name="cards">In one order, or 0 to speak of any number.</param>
    public static ImmutableArray<string> Steps(int cards) =>
    [
        "Open the page Custom Game Cards (63 x 88mm).",
        "Card stock: \"(S33) Superior Smooth\".",
        (cards == 0 ? "Size of deck: the smallest \"Up to\" size that holds all your cards." : Invariant($"Size of deck: \"Up to {DeckSizeFor(cards)} cards\"."))
            + " Leave the rest as it is and press \"Start your design\".",
        (cards == 0 ? "Type in your exact number of cards" : Invariant($"Type in {cards} as the number of cards")) + ". Under \"Image & Text\", choose \"Different for all fronts\".",
        "Press \"Upload images\", open the Fronts folder, press Ctrl+A to pick every picture, and open them. Wait until they are all listed on the right.",
        "Press \"[Help me autofill images!]\". It puts every card in its place, in order. Wait until every card on the left shows its picture.",
        "Press \"Next Step\". On the page for adding text, close the tip if one pops up, and press \"Next Step\" again.",
        "Under \"Image & Text\", choose \"Same for all backs\". Upload the one picture in the Back folder and press \"[Help me autofill images!]\".",
        "Press \"Next Step\" twice to reach the preview. Look through every card, front and back.",
        "Nothing is ordered until you press \"Add to Cart\" and pay there yourself.",
    ];

    public const string WordingNote = "Checked on the website in December 2026. If an upload gets stuck, upload about 30 pictures at a time, in order.";

    public const string BackNote =
        "MakePlayingCards often refuses orders with the real Magic card back. If yours is refused, choose another back and export again.";

    public static string Checklist(
        string projectName, int cards, IReadOnlyList<MpcProblem> problems, int part = 1, int parts = 1)
    {
        var (width, height) = PixelSize;
        var text = new StringBuilder();
        Line($"{projectName}: MakePlayingCards checklist");
        if (parts > 1)
            Line(Invariant($"Part {part} of {parts}. Each part is a separate order."));
        Line();
        Line(Invariant($"Number of cards: {cards}"));
        Line(Invariant($"Card size: {Card.WidthMm} x {Card.HeightMm} mm"));
        Line(Invariant($"Pictures: {width} x {height} pixels at {Dpi} DPI, with 1/8 inch of bleed on every side"));
        Line();
        Line("STEPS");
        Line(Address);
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

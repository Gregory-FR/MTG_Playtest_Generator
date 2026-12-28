namespace Playtest.Core.Layout;

/// <summary>One card position. <see cref="Card"/> is what the die cuts; <see cref="Bleed"/> is what is printed.</summary>
public sealed record SheetSlot(int Index, int Row, int Column, RectMm Card, RectMm Bleed);

/// <summary>A 3 x 3 block of cards centred on a page, with neighbouring bleeds touching.</summary>
public sealed class SheetLayout
{
    public const int Columns = 3;
    public const int Rows = 3;
    public const int CardsPerSheet = Columns * Rows;

    private const double Tolerance = 1e-9;

    private SheetLayout(PaperSize paper, CutterProfile profile)
    {
        Paper = paper;
        Profile = profile;
        PitchXMm = profile.Card.WidthMm + 2 * profile.BleedMm;
        PitchYMm = profile.Card.HeightMm + 2 * profile.BleedMm;

        var width = Columns * PitchXMm;
        var height = Rows * PitchYMm;
        Block = new RectMm((paper.WidthMm - width) / 2, (paper.HeightMm - height) / 2, width, height);

        Slots = Enumerable.Range(0, CardsPerSheet).Select(i =>
        {
            var (row, column) = (i / Columns, i % Columns);
            var bleed = new RectMm(Block.X + column * PitchXMm, Block.Y + row * PitchYMm, PitchXMm, PitchYMm);
            return new SheetSlot(i, row, column, bleed.Inflate(-profile.BleedMm), bleed);
        }).ToArray();

        GuillotineCutsYMm = Enumerable.Range(0, Rows + 1).Select(r => Block.Y + r * PitchYMm).ToArray();
    }

    public PaperSize Paper { get; }
    public CutterProfile Profile { get; }

    /// <summary>The whole printed area.</summary>
    public RectMm Block { get; }

    public IReadOnlyList<SheetSlot> Slots { get; }

    /// <summary>Distance from one card to the next across the strip.</summary>
    public double PitchXMm { get; }

    /// <summary>Distance from one card to the next down the page, which is also the strip height.</summary>
    public double PitchYMm { get; }

    /// <summary>Heights of the four straight cuts that leave three strips of three cards.</summary>
    public IReadOnlyList<double> GuillotineCutsYMm { get; }

    public double SideMarginMm => Block.X;
    public double TopMarginMm => Block.Y;

    /// <summary>False when the block, after printer correction, is larger than the page.</summary>
    public bool Fits =>
        Block.Width * Profile.Correction.X <= Paper.WidthMm + Tolerance &&
        Block.Height * Profile.Correction.Y <= Paper.HeightMm + Tolerance;

    public static SheetLayout Create(PaperSize paper, CutterProfile profile)
    {
        if (!(profile.BleedMm >= 0 && profile.BleedMm <= CutterProfile.MaxBleedMm))
            throw new ArgumentOutOfRangeException(nameof(profile), $"Bleed must be between 0 and {CutterProfile.MaxBleedMm} mm.");
        if (!(profile.Card.WidthMm > 0 && profile.Card.HeightMm > 0))
            throw new ArgumentOutOfRangeException(nameof(profile), "Card size must be greater than zero.");
        if (!profile.Correction.IsValid)
            throw new ArgumentOutOfRangeException(nameof(profile), "Printer correction must be within 5%.");
        if (!(Math.Abs(profile.BackOffsetXMm) <= CutterProfile.MaxBackOffsetMm && Math.Abs(profile.BackOffsetYMm) <= CutterProfile.MaxBackOffsetMm))
            throw new ArgumentOutOfRangeException(nameof(profile), $"Backs can't be moved more than {CutterProfile.MaxBackOffsetMm} mm.");
        return new SheetLayout(paper, profile);
    }

    public static int SheetsNeeded(int cards) => (Math.Max(0, cards) + CardsPerSheet - 1) / CardsPerSheet;

    /// <summary>Moves a point on the page to where it must be sent so it prints in the right place.</summary>
    public (double X, double Y) ToPrinter(double xMm, double yMm)
    {
        var (cx, cy) = (Paper.WidthMm / 2, Paper.HeightMm / 2);
        return (cx + (xMm - cx) * Profile.Correction.X, cy + (yMm - cy) * Profile.Correction.Y);
    }
}

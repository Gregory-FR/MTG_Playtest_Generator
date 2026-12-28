namespace Playtest.Core.Layout;

public sealed record PaperSize(string Name, double WidthMm, double HeightMm)
{
    public static PaperSize Letter { get; } = new("US Letter", 215.9, 279.4);
    public static PaperSize A4 { get; } = new("A4", 210, 297);

    public static IReadOnlyList<PaperSize> All { get; } = [Letter, A4];
}

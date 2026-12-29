using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Core.Printing;

public sealed record SheetOptions
{
    public const double DefaultDpi = 600;

    public double Dpi { get; init; } = DefaultDpi;

    /// <summary>A page after each sheet, mirrored so each back lands behind its own card.</summary>
    public bool IncludeBacks { get; init; }
}

/// <summary>Counted in different card pictures.</summary>
public readonly record struct SheetProgress(int Drawn, int Total);

public interface ISheetPrinter
{
    /// <exception cref="ArgumentException">There are no cards, or they don't fit on the paper.</exception>
    Task WriteSheetsAsync(
        Project project, SheetOptions options, Stream pdf, IProgress<SheetProgress>? progress = null, CancellationToken cancel = default);

    /// <summary>Always drawn without correction, so it shows what the printer really does.</summary>
    Task WriteTestSheetAsync(PaperSize paper, Stream pdf, CancellationToken cancel = default);
}

public static class TestSheet
{
    public const double AcrossMm = 150;
    public const double DownMm = 200;
}

using System.Collections.Concurrent;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Printing;
using Playtest.Core.Projects;
using SkiaSharp;

namespace Playtest.Rendering.Printing;

/// <summary>Writes PDFs one page at a time. Each different card picture is drawn and stored once, however many copies there are.</summary>
public sealed class SheetPrinter(ICardRenderer renderer, IImageLibrary library) : ISheetPrinter
{
    private const float PointsPerMm = (float)(72 / ArtGeometry.MmPerInch);

    // Page sizes are rounded up to a whole dot at this DPI. At a normal value, A4 would come out slightly too big.
    private const float PageSizeDpi = 7200;
    private const int JpegQuality = 95;
    private static readonly int DrawAtOnce = Math.Clamp(Environment.ProcessorCount - 1, 1, 4);

    /// <param name="Name">Set only when the name itself is drawn, as a placeholder.</param>
    private readonly record struct Picture(ArtRef? Art, string Name);

    private sealed record Page(bool IsBack, IReadOnlyDictionary<int, Picture> Slots);

    public Task WriteSheetsAsync(
        Project project, SheetOptions options, Stream pdf, IProgress<SheetProgress>? progress = null, CancellationToken cancel = default)
    {
        var layout = SheetLayout.Create(project.Paper, project.Cutter);
        if (project.Cards.Count == 0) throw new ArgumentException("There are no cards to print.", nameof(project));
        if (!layout.Fits) throw new ArgumentException("The cards don't fit on this paper.", nameof(project));
        return Task.Run(() => WriteAsync(layout, Plan(project, options.IncludeBacks), options.Dpi, pdf, progress, cancel), cancel);
    }

    public Task WriteTestSheetAsync(PaperSize paper, Stream pdf, CancellationToken cancel = default) => Task.Run(() =>
    {
        using var file = new GuardedStream(pdf);
        using var document = Create(file);
        AddPage(document, paper, canvas => SheetDrawing.DrawTestSheet(canvas, paper));
        document.Close();
        file.ThrowIfFailed();
    }, cancel);

    private List<Page> Plan(Project project, bool includeBacks)
    {
        var pages = new List<Page>();
        foreach (var sheet in project.Cards.Chunk(SheetLayout.CardsPerSheet))
        {
            pages.Add(new Page(false, BySlot(sheet, c => PictureOf(c.Art, c.Nickname ?? c.Name))));
            if (includeBacks)
                pages.Add(new Page(true, BySlot(sheet, c => PictureOf(c.Back ?? project.Back, "Card back"))));
        }
        return pages;

        static Dictionary<int, Picture> BySlot(CardEntry[] sheet, Func<CardEntry, Picture> picture) =>
            sheet.Index().ToDictionary(c => c.Index, c => picture(c.Item));

        Picture PictureOf(ArtRef? art, string name) => new(art, HasPicture(art) ? "" : name);
    }

    private bool HasPicture(ArtRef? art) => art is { LibraryKey: { } key } ? library.Contains(key) : art is { IsReadyToPrint: true };

    private async Task WriteAsync(
        SheetLayout layout, List<Page> pages, double dpi, Stream pdf, IProgress<SheetProgress>? progress, CancellationToken cancel)
    {
        var usesLeft = pages.SelectMany(p => p.Slots.Values).CountBy(p => p).ToDictionary();
        var ready = new ConcurrentDictionary<Picture, SKImage>();
        var (drawn, total) = (0, usesLeft.Count);
        progress?.Report(new SheetProgress(0, total));

        using var file = new GuardedStream(pdf);
        using var document = Create(file);
        try
        {
            foreach (var page in pages)
            {
                var needed = page.Slots.Values.Distinct().Where(p => !ready.ContainsKey(p)).ToArray();
                await Parallel.ForEachAsync(needed, new ParallelOptions { MaxDegreeOfParallelism = DrawAtOnce, CancellationToken = cancel },
                    async (picture, stop) =>
                    {
                        ready[picture] = await DrawAsync(picture, layout.Profile, dpi, stop);
                        progress?.Report(new SheetProgress(Interlocked.Increment(ref drawn), total));
                    });

                var pictures = page.Slots.ToDictionary(s => s.Key, s => ready[s.Value]);
                AddPage(document, layout.Paper, canvas =>
                {
                    if (page.IsBack) SheetDrawing.DrawBacks(canvas, layout, pictures);
                    else SheetDrawing.DrawFronts(canvas, layout, pictures);
                });
                file.ThrowIfFailed();

                // Using the same image object again is what lets the PDF store it once, so each is kept until its last use.
                foreach (var picture in page.Slots.Values)
                {
                    if (--usesLeft[picture] == 0 && ready.TryRemove(picture, out var done))
                        done.Dispose();
                }
            }
            document.Close();
            file.ThrowIfFailed();
        }
        catch
        {
            document.Abort();
            throw;
        }
        finally
        {
            foreach (var image in ready.Values) image.Dispose();
        }
    }

    /// <summary>Kept as a high quality JPEG, which goes into the PDF as it is and takes far less memory than pixels.</summary>
    private async Task<SKImage> DrawAsync(Picture picture, CutterProfile cutter, double dpi, CancellationToken cancel)
    {
        var png = await renderer.RenderAsync(picture.Art, picture.Name, cutter.Card, cutter.BleedMm, dpi, cancel);
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidDataException("A card picture can't be read.");
        using var pixels = bitmap.PeekPixels();
        using var jpeg = pixels.Encode(new SKJpegEncoderOptions(JpegQuality, SKJpegEncoderDownsample.Downsample444, SKJpegEncoderAlphaOption.BlendOnBlack));
        return SKImage.FromEncodedData(jpeg) ?? throw new InvalidDataException("A card picture can't be read.");
    }

    private static SKDocument Create(Stream file) => SKDocument.CreatePdf(file, new SKDocumentPdfMetadata
    {
        Title = "Playtest cards",
        Creator = "MTG Playtest Generator",
        RasterDpi = PageSizeDpi,
        EncodingQuality = JpegQuality,
    });

    private static void AddPage(SKDocument document, PaperSize paper, Action<SKCanvas> draw)
    {
        using var canvas = document.BeginPage((float)(paper.WidthMm / ArtGeometry.MmPerInch * 72), (float)(paper.HeightMm / ArtGeometry.MmPerInch * 72));
        canvas.Scale(PointsPerMm);
        draw(canvas);
        document.EndPage();
    }
}

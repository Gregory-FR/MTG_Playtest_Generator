using System.Globalization;
using Playtest.Core.Export;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Core.Storage;

namespace Playtest.Services.Export;

public sealed class MpcExporter(ICardRenderer renderer, IImageLibrary library) : IMpcExporter
{
    // Each picture in progress can need a few hundred megabytes, so only two at once.
    private const int PicturesAtOnce = 2;

    /// <summary>One distinct picture and every file that needs it.</summary>
    private sealed record Picture(ArtRef? Art, string Name, bool IsBack, List<string> Files);

    private sealed record Part(string TemporaryFolder, IReadOnlyList<CardEntry> Cards);

    public IReadOnlyList<MpcProblem> Check(Project project) =>
        [.. CheckCards(project.Cards), .. CheckBack(project.Back)];

    public Task<IReadOnlyList<MpcFolder>> ExportAsync(
        MpcExportRequest request, IProgress<MpcProgress>? progress = null, CancellationToken cancel = default)
    {
        var count = request.Project.Cards.Count;
        if (count == 0)
            throw new ArgumentException("There are no cards to export.", nameof(request));
        if (count > MpcOrder.MaxCards && !request.SplitLargeOrder)
            throw new ArgumentException("There are too many cards for one order.", nameof(request));
        if (!MpcOrder.DpiChoices.Contains(request.Dpi))
            throw new ArgumentOutOfRangeException(nameof(request), "That quality isn't offered.");
        return Task.Run(() => RunAsync(request, progress, cancel), cancel);
    }

    private async Task<IReadOnlyList<MpcFolder>> RunAsync(
        MpcExportRequest request, IProgress<MpcProgress>? progress, CancellationToken cancel)
    {
        // Work in the same place as the result, so putting it in place at the end is instant.
        var temporary = Path.Combine(request.ParentFolder, $".mpc-export-{Guid.NewGuid():N}.tmp");
        try
        {
            var parts = request.Project.Cards.Chunk(MpcOrder.MaxCards)
                .Select((cards, i) => new Part(Path.Combine(temporary, (i + 1).ToString(CultureInfo.InvariantCulture)), cards))
                .ToArray();
            foreach (var part in parts)
            {
                Directory.CreateDirectory(Path.Combine(part.TemporaryFolder, "Fronts"));
                Directory.CreateDirectory(Path.Combine(part.TemporaryFolder, "Back"));
            }
            await DrawAsync(PlanPictures(request.Project, parts), request, progress, cancel);
            await WriteChecklistsAsync(request, parts, cancel);
            cancel.ThrowIfCancellationRequested();
            return await PutInPlaceAsync(request, parts);
        }
        catch (InvalidDataException e)
        {
            throw new MpcExportException("One of the card pictures is damaged and can't be read. Choose its art again, then export.", e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new MpcExportException(
                "The files couldn't be written. Check that the disk isn't full and the folder can be written to, or choose another folder.", e);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    private List<Picture> PlanPictures(Project project, Part[] parts)
    {
        var pictures = new Dictionary<string, Picture>();
        foreach (var part in parts)
        {
            for (var i = 0; i < part.Cards.Count; i++)
            {
                var card = part.Cards[i];
                var key = DrawnKey(card.Art) ?? $"name:{card.Name}"; // art that can't be drawn becomes the name
                if (!pictures.TryGetValue(key, out var picture))
                    pictures.Add(key, picture = new Picture(card.Art, card.Name, IsBack: false, []));
                var name = $"{(i + 1).ToString("000", CultureInfo.InvariantCulture)} {SafeFileName.From(card.Name, "Card")}.png";
                picture.Files.Add(Path.Combine(part.TemporaryFolder, "Fronts", name));
            }
        }
        var backs = parts.Select(p => Path.Combine(p.TemporaryFolder, "Back", "Card back.png")).ToList();
        return [.. pictures.Values, new Picture(project.Back, "Card back", IsBack: true, backs)];
    }

    private async Task DrawAsync(
        List<Picture> pictures, MpcExportRequest request, IProgress<MpcProgress>? progress, CancellationToken cancel)
    {
        var (done, total) = (0, request.Project.Cards.Count);
        var counting = new Lock();
        progress?.Report(new MpcProgress(0, total));
        await Parallel.ForEachAsync(
            pictures,
            new ParallelOptions { MaxDegreeOfParallelism = PicturesAtOnce, CancellationToken = cancel },
            async (picture, stop) =>
            {
                var png = PngDpi.Set(
                    await renderer.RenderAsync(picture.Art, picture.Name, MpcOrder.Card, ArtGeometry.MpcBleedMm, request.Dpi, stop),
                    request.Dpi);
                foreach (var file in picture.Files)
                {
                    await File.WriteAllBytesAsync(file, png, stop);
                    if (picture.IsBack)
                        continue;
                    lock (counting) // so the count never appears to go backwards
                        progress?.Report(new MpcProgress(++done, total));
                }
            });
    }

    private async Task WriteChecklistsAsync(MpcExportRequest request, Part[] parts, CancellationToken cancel)
    {
        for (var i = 0; i < parts.Length; i++)
        {
            var problems = CheckCards(parts[i].Cards).Concat(CheckBack(request.Project.Back)).ToArray();
            var text = MpcOrder.Checklist(
                request.Project.Name, parts[i].Cards.Count, request.Dpi, problems, i + 1, parts.Length);
            await File.WriteAllTextAsync(Path.Combine(parts[i].TemporaryFolder, "Checklist.txt"), text, cancel);
        }
    }

    private static async Task<IReadOnlyList<MpcFolder>> PutInPlaceAsync(MpcExportRequest request, Part[] parts)
    {
        // On Windows a virus scanner can hold a new file for a moment, which blocks moving its folder.
        const int attempts = 6;
        for (var attempt = 1; ; attempt++)
        {
            var targets = ChooseTargets(request, parts.Length);
            var moved = 0;
            try
            {
                for (; moved < parts.Length; moved++)
                    Directory.Move(parts[moved].TemporaryFolder, targets[moved]);
                return [.. parts.Select((p, i) => new MpcFolder(targets[i], p.Cards.Count))];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // All of the parts or none of them.
                while (moved-- > 0)
                    Directory.Move(targets[moved], parts[moved].TemporaryFolder);
                if (attempt == attempts)
                    throw;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), CancellationToken.None);
        }
    }

    /// <summary>The first set of names where none is taken, so nothing is ever overwritten.</summary>
    private static string[] ChooseTargets(MpcExportRequest request, int parts)
    {
        var name = SafeFileName.From(request.Project.Name, "Project") + " MPC";
        for (var number = 1; ; number++)
        {
            var numbered = number == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{name} {number}");
            var targets = Enumerable.Range(1, parts)
                .Select(p => parts == 1 ? numbered : string.Create(CultureInfo.InvariantCulture, $"{numbered} part {p}"))
                .Select(n => Path.Combine(request.ParentFolder, n))
                .ToArray();
            if (!targets.Any(Path.Exists))
                return targets;
        }
    }

    private IEnumerable<MpcProblem> CheckCards(IEnumerable<CardEntry> cards) => cards
        .Select(c => (c.Name, Problem: ProblemWith(c.Art)))
        .Where(c => c.Problem is not null)
        .GroupBy(c => (Name: c.Name.ToUpperInvariant(), c.Problem))
        .Select(g => new MpcProblem(g.First().Name, g.Count(), g.Key.Problem!.Value));

    private IEnumerable<MpcProblem> CheckBack(ArtRef back) =>
        ProblemWith(back) is { } problem ? [new MpcProblem("Card back", 1, problem)] : [];

    private MpcProblemKind? ProblemWith(ArtRef? art) =>
        art is null ? MpcProblemKind.NoArt
        : DrawnKey(art) is null ? MpcProblemKind.PictureMissing
        : art.IsReadyToPrint ? null
        : MpcProblemKind.PreviewOnly;

    /// <summary>Identifies what the renderer will draw, or null when all it can draw is the name.</summary>
    private string? DrawnKey(ArtRef? art) =>
        art?.BestKey is { } key && library.Contains(key) ? $"image:{key}"
        : art is not null && CardBacks.IsBuiltIn(art) ? $"built-in:{art.Key}"
        : null;

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The reason the export stopped matters more than a leftover temporary folder.
        }
    }
}

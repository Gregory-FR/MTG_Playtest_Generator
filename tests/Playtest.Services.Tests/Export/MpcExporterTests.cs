using System.Buffers.Binary;
using Playtest.Core.Export;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Rendering.Cards;
using Playtest.Services.Export;
using SkiaSharp;

namespace Playtest.Services.Tests.Export;

public sealed class MpcExporterTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeLibrary _library = new();
    private readonly CountingRenderer _renderer = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    private Task<IReadOnlyList<MpcFolder>> Export(Project project, bool split = false, IProgress<MpcProgress>? progress = null, CancellationToken? cancel = null) =>
        new MpcExporter(_renderer, _library).ExportAsync(
            new MpcExportRequest(project, _folder.Path, split), progress, cancel ?? Cancel);

    private static string[] Fronts(MpcFolder folder) =>
        [.. Directory.GetFiles(Path.Combine(folder.Path, "Fronts")).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    private string[] TopLevel => [.. Directory.GetFileSystemEntries(_folder.Path).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    private ArtRef Art(string name)
    {
        _library.Keys.Add(name);
        return new ArtRef(ArtKind.Upload, name, name, name);
    }

    [Fact]
    public async Task Every_physical_card_gets_a_numbered_file_in_order_and_there_is_one_back()
    {
        var project = Project.Create("My: deck").AddCards("Stomping Ground", 2).AddCards("Fire // Ice").AddCards("Stomping Ground");

        var folder = Assert.Single(await Export(project));

        Assert.Equal(Path.Combine(_folder.Path, "My- deck MPC"), folder.Path);
        Assert.Equal(4, folder.CardCount);
        Assert.Equal(["001 Stomping Ground.png", "002 Stomping Ground.png", "003 Fire - Ice.png", "004 Stomping Ground.png"], Fronts(folder));
        Assert.Single(Directory.GetFiles(Path.Combine(folder.Path, "Back")));
        Assert.Equal(6, _folder.Files.Length); // with the checklist
        Assert.Equal(["My- deck MPC"], TopLevel);
    }

    [Fact]
    public async Task Real_files_have_the_right_size_bleed_and_dpi()
    {
        var project = Project.Create("Deck").AddCards("Forest", 2);
        var exporter = new MpcExporter(new CardRenderer(_library), _library);

        await exporter.ExportAsync(new MpcExportRequest(project, _folder.Path), cancel: Cancel);

        var pictures = _folder.Files.Where(f => f.EndsWith(".png", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, pictures.Length);
        foreach (var file in pictures)
        {
            var png = await File.ReadAllBytesAsync(file, Cancel);
            using var decoded = SKBitmap.Decode(png);
            Assert.Equal((2184, 2972), (decoded.Width, decoded.Height));
            Assert.Equal(2, png[25]); // plain colour, with no see-through layer
            Assert.Equal("pHYs", System.Text.Encoding.ASCII.GetString(png, 37, 4));
            Assert.Equal(31496u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(41))); // 800 DPI in dots per metre
        }
    }

    [Fact]
    public async Task Each_different_art_is_drawn_once_with_bleed()
    {
        var (a, b) = (Art("a"), Art("b"));
        var project = Project.Create("Deck").AddCards("Forest", 5).AddCards("Woodland").AddCards("Bare", 2).AddCards("Other", 2);
        for (var i = 0; i < 5; i++)
            project = project.SetArt(project.Cards[i].Id, i < 3 ? a : b);
        project = project.SetArt(project.Cards[5].Id, a with { Label = "Same picture" });

        await Export(project);

        // a, b, two different names without art, and the back.
        Assert.Equal(["Back", "Bare", "Other", "a", "b"], _renderer.Drawn.Order(StringComparer.Ordinal));
        Assert.All(_renderer.Bleeds, bleed => Assert.Equal(ArtGeometry.MpcBleedMm, bleed));
    }

    [Fact]
    public async Task An_earlier_export_is_never_overwritten()
    {
        var project = Project.Create("Deck").AddCards("Forest");
        await Export(project);
        await File.WriteAllTextAsync(Path.Combine(_folder.Path, "Deck MPC 2"), "mine", Cancel);

        await Export(project);

        Assert.Equal(["Deck MPC", "Deck MPC 2", "Deck MPC 3"], TopLevel);
        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(_folder.Path, "Deck MPC 2"), Cancel));
    }

    [Fact]
    public async Task More_than_one_order_is_split_into_complete_parts_only_when_agreed()
    {
        var project = Project.Create("Big").AddCards("Forest", 612).AddCards("Last one");
        await Assert.ThrowsAsync<ArgumentException>(() => Export(project));
        Directory.CreateDirectory(Path.Combine(_folder.Path, "Big MPC part 2")); // one name taken moves the whole set on

        var folders = await Export(project, split: true);

        Assert.Equal(["Big MPC 2 part 1", "Big MPC 2 part 2"], folders.Select(f => Path.GetFileName(f.Path)));
        Assert.Equal([612, 1], folders.Select(f => f.CardCount));
        Assert.Equal(612, Fronts(folders[0]).Length);
        Assert.Equal(["001 Last one.png"], Fronts(folders[1]));
        Assert.All(folders, f => Assert.Single(Directory.GetFiles(Path.Combine(f.Path, "Back"))));
        Assert.Contains("Part 2 of 2", await File.ReadAllTextAsync(Path.Combine(folders[1].Path, "Checklist.txt"), Cancel));
        Assert.Equal(3, _renderer.Drawn.Count);
    }

    [Fact]
    public async Task Exactly_612_cards_is_one_order() =>
        Assert.Equal(612, Fronts(Assert.Single(await Export(Project.Create("Full").AddCards("Forest", 612)))).Length);

    [Fact]
    public async Task Cancelling_part_way_leaves_nothing_behind()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var project = Project.Create("Deck").AddCards("Forest", 3).AddCards("Island", 3);
        var progress = new ProgressTo(p => { if (p.Done == 2) cancel.Cancel(); });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Export(project, progress: progress, cancel: cancel.Token));

        Assert.Empty(TopLevel);
    }

    [Fact]
    public async Task A_failure_part_way_leaves_nothing_behind_and_is_explained()
    {
        _renderer.FailOn = "Island";
        await File.WriteAllTextAsync(Path.Combine(_folder.Path, "mine.txt"), "keep", Cancel);

        var error = await Assert.ThrowsAsync<MpcExportException>(() => Export(Project.Create("Deck").AddCards("Forest", 3).AddCards("Island")));

        Assert.Contains("disk isn't full", error.Message);
        Assert.Equal(["mine.txt"], TopLevel);
    }

    [Fact]
    public async Task Progress_counts_up_to_every_card()
    {
        var seen = new List<MpcProgress>();
        await Export(Project.Create("Deck").AddCards("Forest", 3).AddCards("Island", 2), progress: new ProgressTo(seen.Add));

        Assert.Equal(Enumerable.Range(0, 6).Select(i => new MpcProgress(i, 5)), seen);
    }

    [Fact]
    public async Task Cards_that_would_print_badly_are_counted_and_written_in_the_checklist()
    {
        _library.Keys.Add("small");
        var project = Project.Create("Deck").AddCards("Forest", 2).AddCards("forest").AddCards("Island").AddCards("Swamp").AddCards("Plains");
        project = project
            .SetArt(project.Cards[3].Id, new ArtRef(ArtKind.Drive, "x", "x", PreviewKey: "small"))
            .SetArt(project.Cards[4].Id, new ArtRef(ArtKind.Drive, "y", "y", "deleted"))
            .SetArt(project.Cards[5].Id, Art("good")) with { Back = new ArtRef(ArtKind.Upload, "z", "z", "deleted") };

        var problems = new MpcExporter(_renderer, _library).Check(project);

        Assert.Equal(
            [
                new("Forest", 3, MpcProblemKind.NoArt), new("Island", 1, MpcProblemKind.PreviewOnly),
                new("Swamp", 1, MpcProblemKind.PictureMissing), new("Card back", 1, MpcProblemKind.PictureMissing),
            ],
            problems);
        var folder = Assert.Single(await Export(project));
        Assert.Contains("- 3 x Forest", await File.ReadAllTextAsync(Path.Combine(folder.Path, "Checklist.txt"), Cancel));
    }

    [Fact]
    public async Task The_checklist_says_what_is_wrong_with_each_card()
    {
        _library.Keys.Add("small");
        var project = Project.Create("Deck").AddCards("Forest", 2).AddCards("Island").AddCards("Swamp").AddCards("swamp").AddCards("Swamp").AddCards("Plains").AddCards("Star");
        ArtRef?[] art =
        [
            null, null,
            new(ArtKind.Drive, "x", "x", PreviewKey: "small"),
            new(ArtKind.Drive, "y", "y"), new(ArtKind.Drive, "y", "y", PreviewKey: "deleted"), new(ArtKind.Drive, "y", "y", "deleted", "small"),
            Art("good"), CardBacks.Star,
        ];
        project = project with { Cards = [.. project.Cards.Zip(art, (c, a) => c with { Art = a })], Back = new ArtRef(ArtKind.Upload, "z", "z", PreviewKey: "small") };

        var folder = Assert.Single(await Export(project));

        Assert.Equal(
            [
                "- 2 x Forest: no art chosen, so only its name will be printed",
                "- 1 x Island: only a small preview picture, so it may print blurry",
                "- 3 x Swamp: its picture can't be found on this computer, so only its name will be printed",
                "- 1 x Card back: only a small preview picture, so it may print blurry",
            ],
            (await File.ReadAllLinesAsync(Path.Combine(folder.Path, "Checklist.txt"), Cancel)).Where(l => l.StartsWith("- ", StringComparison.Ordinal)));
    }

    private sealed class ProgressTo(Action<MpcProgress> onReport) : IProgress<MpcProgress>
    {
        public void Report(MpcProgress value) => onReport(value);
    }

    private sealed class CountingRenderer : ICardRenderer
    {
        private static readonly byte[] Png = Images.TestImages.Make(SKEncodedImageFormat.Png);
        private readonly Lock _lock = new();

        public List<string> Drawn { get; } = [];
        public List<double> Bleeds { get; } = [];
        public string? FailOn { get; set; }

        public Task<byte[]> RenderAsync(ArtRef? art, string name, CardFormat card, double bleedMm, double dpi, CancellationToken cancel = default)
        {
            if (name == FailOn) throw new IOException("Disk full");
            lock (_lock)
            {
                Drawn.Add(name == "Card back" ? "Back" : art?.LibraryKey ?? name);
                Bleeds.Add(bleedMm);
            }
            return Task.FromResult(Png);
        }
    }

    private sealed class FakeLibrary : IImageLibrary
    {
        public HashSet<string> Keys { get; } = [];
        public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
        public bool Contains(string key) => Keys.Contains(key);
        public Stream OpenRead(string key) => throw new NotSupportedException();
        public bool Remove(string key) => throw new NotSupportedException();
    }
}

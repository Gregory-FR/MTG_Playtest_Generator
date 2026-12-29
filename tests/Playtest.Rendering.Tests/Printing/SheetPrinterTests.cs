using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Printing;
using Playtest.Core.Projects;
using Playtest.Rendering.Printing;
using SkiaSharp;

namespace Playtest.Rendering.Tests.Printing;

public class SheetPrinterTests
{
    private readonly FakeRenderer _renderer = new();
    private readonly Library _library = new();

    private static ArtRef Art(string key) => new(ArtKind.Upload, key, key, key);

    private static Project Deck(params string[] art)
    {
        var project = Project.Create();
        foreach (var (i, key) in art.Index())
        {
            project = project.AddCards($"Card {i}");
            project = project.SetArt(project.Cards[^1].Id, Art(key));
        }
        return project;
    }

    private async Task<string> Print(Project project, SheetOptions? options = null, IProgress<SheetProgress>? progress = null)
    {
        using var pdf = new MemoryStream();
        await new SheetPrinter(_renderer, _library).WriteSheetsAsync(
            project, options ?? new SheetOptions { Dpi = 100 }, pdf, progress, TestContext.Current.CancellationToken);
        return Encoding.Latin1.GetString(pdf.ToArray());
    }

    private static int Count(string pdf, string pattern) => Regex.Count(pdf, pattern);

    private static double[] PageSizeMm(string pdf) =>
        [.. Regex.Match(pdf, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]").Groups.Values.Skip(1)
            .Select(g => double.Parse(g.Value, CultureInfo.InvariantCulture) / 72 * 25.4)];

    [Fact]
    public async Task Ten_cards_make_two_pages_of_the_exact_paper_size()
    {
        var pdf = await Print(Deck([.. Enumerable.Repeat("a", 10)]));

        Assert.StartsWith("%PDF-", pdf);
        Assert.Contains("%%EOF", pdf);
        Assert.Equal(2, Count(pdf, @"/Type /Page\b(?!s)"));
        Assert.Equal(215.9, PageSizeMm(pdf)[0], .005);
        Assert.Equal(279.4, PageSizeMm(pdf)[1], .005);
    }

    [Fact]
    public async Task A4_is_exactly_A4()
    {
        var size = PageSizeMm(await Print(Deck("a") with { Paper = PaperSize.A4 }));
        Assert.Equal(210, size[0], .005);
        Assert.Equal(297, size[1], .005);
    }

    [Fact]
    public async Task The_same_art_is_drawn_and_stored_once_even_across_pages()
    {
        var pdf = await Print(Deck(["a", "b", .. Enumerable.Repeat("a", 17)]));

        Assert.Equal(["a", "b"], _renderer.Drawn.Select(d => d.Art!.Key).Order());
        Assert.Equal(2, Count(pdf, "/Subtype /Image"));
        Assert.Equal(2, Count(pdf, "/DCTDecode"));
    }

    [Fact]
    public async Task Cards_are_drawn_at_600_DPI_with_bleed_unless_told_otherwise()
    {
        await Print(Deck("a"), new SheetOptions());
        var (_, _, bleed, dpi) = Assert.Single(_renderer.Drawn);
        Assert.Equal((1.5, 600), (bleed, dpi));
    }

    [Fact]
    public async Task Cards_without_art_each_keep_their_own_name()
    {
        await Print(Project.Create().AddCards("Forest", 2).AddCards("Island"));
        Assert.Equal(["Forest", "Island"], _renderer.Drawn.Select(d => d.Name).Order());
    }

    [Fact]
    public async Task A_card_whose_picture_is_gone_prints_its_name()
    {
        _library.Missing.Add("gone");
        await Print(Deck("here", "gone"));
        Assert.Equal([("gone", "Card 1"), ("here", "")], _renderer.Drawn.Select(d => (d.Art!.Key, d.Name)).Order());
    }

    [Fact]
    public async Task Backs_follow_each_sheet_and_a_card_can_have_its_own()
    {
        var deck = Deck([.. Enumerable.Repeat("a", 10)]);
        deck = deck with { Cards = deck.Cards.SetItem(0, deck.Cards[0] with { Back = Art("own") }) };

        var pdf = await Print(deck, new SheetOptions { Dpi = 100, IncludeBacks = true });

        Assert.Equal(4, Count(pdf, @"/Type /Page\b(?!s)"));
        Assert.Equal(["a", "own", "plain-back"], _renderer.Drawn.Select(d => d.Art!.Key).Order());
    }

    [Fact]
    public async Task Progress_reaches_the_total()
    {
        var progress = new Log();
        await Print(Deck("a", "b", "c", "a"), progress: progress);
        Assert.Contains(new SheetProgress(0, 3), progress.Seen);
        Assert.Contains(new SheetProgress(3, 3), progress.Seen);
    }

    [Fact]
    public async Task An_empty_project_or_one_too_big_for_the_paper_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Print(Project.Create()));
        await Assert.ThrowsAsync<ArgumentException>(() => Print(Deck("a") with { Cutter = CutterProfile.Default with { BleedMm = 3 } }));
    }

    [Fact]
    public async Task A_full_disk_is_an_ordinary_error()
    {
        await Assert.ThrowsAsync<IOException>(() => new SheetPrinter(_renderer, _library).WriteSheetsAsync(
            Deck("a"), new SheetOptions { Dpi = 100 }, new FullDisk(), null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<IOException>(() => new SheetPrinter(_renderer, _library).WriteTestSheetAsync(
            PaperSize.A4, new FullDisk(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Cancelling_stops_part_way()
    {
        using var cancel = new CancellationTokenSource();
        _renderer.OnDraw = art => { if (art!.Key == "c9") cancel.Cancel(); };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SheetPrinter(_renderer, _library).WriteSheetsAsync(
            Deck([.. Enumerable.Range(0, 60).Select(i => $"c{i}")]), new SheetOptions { Dpi = 100 }, new MemoryStream(), null, cancel.Token));

        Assert.InRange(_renderer.Drawn.Count, 1, 20);
    }

    [Fact]
    public async Task The_test_sheet_is_one_page()
    {
        using var pdf = new MemoryStream();
        await new SheetPrinter(_renderer, _library).WriteTestSheetAsync(PaperSize.A4, pdf, TestContext.Current.CancellationToken);
        var text = Encoding.Latin1.GetString(pdf.ToArray());
        Assert.Equal(1, Count(text, @"/Type /Page\b(?!s)"));
        Assert.Equal(210, PageSizeMm(text)[0], .005);
    }

    private sealed class Log : IProgress<SheetProgress>
    {
        private readonly List<SheetProgress> _seen = [];
        public IReadOnlyList<SheetProgress> Seen { get { lock (_seen) return [.. _seen]; } }
        public void Report(SheetProgress value) { lock (_seen) _seen.Add(value); }
    }

    private sealed class Library : IImageLibrary
    {
        public HashSet<string> Missing { get; } = [];
        public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
        public bool Contains(string key) => !Missing.Contains(key);
        public Stream OpenRead(string key) => throw new NotSupportedException();
        public bool Remove(string key) => throw new NotSupportedException();
    }

    private sealed class FullDisk : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Disk full");
    }

    private sealed class FakeRenderer : ICardRenderer
    {
        private readonly List<(ArtRef? Art, string Name, double Bleed, double Dpi)> _drawn = [];
        public IReadOnlyList<(ArtRef? Art, string Name, double Bleed, double Dpi)> Drawn { get { lock (_drawn) return [.. _drawn]; } }
        public Action<ArtRef?>? OnDraw { get; set; }

        public Task<byte[]> RenderAsync(
            ArtRef? art, string name, CardFormat card, double bleedMm, double dpi, CancellationToken cancel = default)
        {
            lock (_drawn) _drawn.Add((art, name, bleedMm, dpi));
            OnDraw?.Invoke(art);
            using var bitmap = new SKBitmap(66, 91);
            bitmap.Erase(new SKColor((uint)HashCode.Combine(art, name) | 0xFF000000));
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return Task.FromResult(data.ToArray());
        }
    }
}

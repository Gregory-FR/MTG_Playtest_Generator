using System.Text;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.UI.Tests.TestSupport;

// Its "picture" is just the face's title and DPI, so tests can see which face is on screen.
internal sealed class FakeCreatorRenderer : ICustomCardRenderer
{
    public IReadOnlyList<FrameStyleInfo> Styles { get; } = [new("standard", "Standard"), new("borderless", "Borderless"), new("old", "Old") { IsRetired = true }, new("real-modern", "Modern") { IsReal = true }, new("real-show", "Show") { IsReal = true, IsShowcase = true }];
    private readonly List<(CustomFace Face, double Dpi)> _drawn = [];

    // Whether a full preview was started, not just a small one.
    public bool Has(string name)
    {
        lock (_drawn) return _drawn.Exists(d => d.Face.Name == name && d.Dpi > 100);
    }

    // Whether each drawing filled its gaps roughly or finely.
    public List<bool> Quick { get; } = [];

    // When set, previews wait for this.
    public TaskCompletionSource? Hold { get; set; }

    public Func<CustomFace, double, Exception?> Fails { get; set; } = (_, _) => null;

    public bool Suits(CustomFace face, string style) => true;
    public Task<IReadOnlyDictionary<string, byte[]>> DrawTextSymbolsAsync(IReadOnlyCollection<string> codes, CancellationToken cancel = default) =>
        Task.FromResult<IReadOnlyDictionary<string, byte[]>>(codes.ToDictionary(c => c, Encoding.UTF8.GetBytes));
    public Task<byte[]?> DrawArtAsync(string artKey, CancellationToken cancel = default) => Task.FromResult<byte[]?>(Encoding.UTF8.GetBytes(artKey));

    // Whether the frame and the text were left out.
    public List<bool> ArtOnly { get; } = [];

    public FramePart SeeThrough { get; set; }

    // Whether a quick drawing says a finer one is worth it.
    public bool IsRough { get; set; }

    public async Task<DrawnCard> DrawLayersAsync(CustomFace face, double dpi, bool isArtOnly = false, bool isQuick = false, CancellationToken cancel = default)
    {
        lock (_drawn) ArtOnly.Add(isArtOnly);
        var drawn = await DrawAsync(face, dpi, cancel, isQuick);
        return isArtOnly ? drawn : drawn with { Frame = Encoding.UTF8.GetBytes($"frame {face.Style}"), Words = Encoding.UTF8.GetBytes($"text {face.Title}"), SeeThrough = SeeThrough };
    }
    public Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default) => Task.FromResult<byte[]?>(null);

    public async Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default, bool isQuick = false)
    {
        lock (_drawn) Quick.Add(isQuick);
        if (Fails(face, dpi) is { } problem) throw problem;
        lock (_drawn) _drawn.Add((face, dpi));
        if (Hold is { } hold && dpi is > 100 and < 800) await hold.Task;
        cancel.ThrowIfCancellationRequested();
        var parts = Enum.GetValues<CardPart>().Where(p => p != CardPart.RealName || face.Nickname is not null);
        var area = new RectMm(5, 10, 50, 40);
        return new DrawnCard(Encoding.UTF8.GetBytes($"{face.Title}@{dpi}"), [.. parts.Select(p => new CardRegion(p, area))],
            face.ArtKey is null ? [new(CardPart.Art, "This card has no art yet.")] : [])
        {
            Art = face.ArtKey is null ? null : new PlacedArt(area, face.Crop.Place(2000, 1000, area)) { Kept = face.Crop.Kept(face.Crop.Place(2000, 1000, area)) },
            IsRough = IsRough && isQuick,
        };
    }
}

internal sealed class FakeMadeCards : ICustomCardStore
{
    public Dictionary<Guid, CustomCard> Saved { get; } = [];
    public bool DiskIsFull { get; set; }

    public Task<IReadOnlyList<CustomCardSummary>> ListAsync(CancellationToken cancel = default) => Task.FromResult<IReadOnlyList<CustomCardSummary>>(
        [.. Saved.Values.Select(c => new CustomCardSummary(c.Id, c.DisplayName, c.Front.TypeLine, DateTimeOffset.UnixEpoch))]);

    public Task<CustomCard> LoadAsync(Guid id, CancellationToken cancel = default) => Task.FromResult(Saved[id]);

    public Task SaveAsync(CustomCard card, CancellationToken cancel = default)
    {
        if (DiskIsFull) throw new IOException("Disk full");
        Saved[card.Id] = card;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancel = default)
    {
        Saved.Remove(id);
        return Task.CompletedTask;
    }
}

// A promo set (p before the code) wears the symbol of its main set.
internal sealed class FakeSymbols : ISetSymbols
{
    public Task<IReadOnlyList<SetSymbolChoice>> ListAsync(CancellationToken cancel = default) => Task.FromResult<IReadOnlyList<SetSymbolChoice>>(
        [new("fic", "Final Fantasy Commander", "fic Final Fantasy Commander"), new("fin", "Final Fantasy", "fin Final Fantasy"), new("khm", "Kaldheim", "khm Kaldheim")]);

    public Task<string> ForAsync(string printed, CancellationToken cancel = default) => Task.FromResult(printed.StartsWith('p') ? printed[1..] : printed);
}

internal sealed class FakeRemaker : ICardRemaker
{
    public string? Problem { get; set; }

    public ArtRef? LastCurrent { get; private set; }

    public Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default)
    {
        LastCurrent = current;
        return Problem is null ? Task.FromResult(new CustomFace { Name = cardName, Style = "real-show", ArtKey = "art", ArtName = "Art by X (Scryfall)", Crop = ArtCrop.Automatic, SetSymbol = "fin-r" })
            : Task.FromException<CustomFace>(new OutsideServiceException(Problem));
    }
}

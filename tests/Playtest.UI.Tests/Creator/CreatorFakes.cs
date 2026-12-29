using System.Text;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.UI.Tests.Creator;

/// <summary>Answers with a "picture" that is just the face's title, so tests can see which face is on screen.</summary>
internal sealed class FakeCreatorRenderer : ICustomCardRenderer
{
    public IReadOnlyList<FrameStyleInfo> Styles { get; } = [new("standard", "Standard"), new("borderless", "Borderless"), new("old", "Old") { IsRetired = true }, new("real-modern", "Modern") { IsReal = true }, new("real-show", "Show") { IsReal = true, IsShowcase = true }];
    private readonly List<(CustomFace Face, double Dpi)> _drawn = [];

    /// <summary>True once a full preview of a face with this name has been started.</summary>
    public bool Has(string name)
    {
        lock (_drawn) return _drawn.Exists(d => d.Face.Name == name && d.Dpi > 100);
    }

    /// <summary>When set, drawings wait for this, as a slow PC's would.</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>When set, a face for which this gives an exception fails with it.</summary>
    public Func<CustomFace, double, Exception?> Fails { get; set; } = (_, _) => null;

    public bool Suits(CustomFace face, string style) => true;
    public int ArtDpi(CustomFace face, int width, int height) => throw new NotSupportedException();
    public Task<byte[]?> DrawSymbolAsync(string symbol, CancellationToken cancel = default) => Task.FromResult<byte[]?>(null);

    public async Task<DrawnCard> DrawAsync(CustomFace face, double dpi, CancellationToken cancel = default)
    {
        if (Fails(face, dpi) is { } problem) throw problem;
        lock (_drawn) _drawn.Add((face, dpi));
        if (Hold is { } hold && dpi is > 100 and < 800) await hold.Task;
        cancel.ThrowIfCancellationRequested();
        var parts = Enum.GetValues<CardPart>().Where(p => p != CardPart.RealName || face.Nickname is not null);
        var area = new RectMm(5, 10, 50, 40);
        return new DrawnCard(Encoding.UTF8.GetBytes($"{face.Title}@{dpi}"), [.. parts.Select(p => new CardRegion(p, area))],
            face.ArtKey is null ? [new(CardPart.Art, "This card has no art yet.")] : [])
        {
            Art = face.ArtKey is null ? null : new PlacedArt(area, face.Crop.Place(2000, 1000, area)),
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

/// <summary>Three sets. The promo one wears the symbol of its main set.</summary>
internal sealed class FakeSymbols : ISetSymbols
{
    public string? OfArt { get; set; }

    public Task<IReadOnlyList<SetSymbolChoice>> ListAsync(CancellationToken cancel = default) => Task.FromResult<IReadOnlyList<SetSymbolChoice>>(
        [new("fic", "Final Fantasy Commander", "fic Final Fantasy Commander"), new("fin", "Final Fantasy", "fin Final Fantasy"), new("khm", "Kaldheim", "khm Kaldheim")]);

    public Task<string> ForAsync(string printed, CancellationToken cancel = default) => Task.FromResult(printed.StartsWith('p') ? printed[1..] : printed);
    public Task<string?> OfArtAsync(ArtRef art, CancellationToken cancel = default) => Task.FromResult(OfArt);
}

internal sealed class FakeRemaker : ICardRemaker
{
    public string? Problem { get; set; }

    private ArtRef Made(string key) => Problem is null ? new(ArtKind.Frame, key, "Borderless frame") : throw new OutsideServiceException(Problem);
    public Task<ArtRef> FullArtAsync(string cardName, ArtRef? current, CancellationToken cancel = default) => Task.FromResult(Made("full"));
    public Task<ArtRef> WithPictureAsync(string cardName, ArtRef? current, string picture, CancellationToken cancel = default) => Task.FromResult(Made($"own {picture}"));
    public Task<CustomFace> FaceAsync(string cardName, ArtRef? current, CancellationToken cancel = default) => Task.FromResult(new CustomFace { Name = cardName, Style = "real-show" });
}

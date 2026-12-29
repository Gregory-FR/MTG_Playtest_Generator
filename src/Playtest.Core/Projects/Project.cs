using System.Collections.Immutable;
using Playtest.Core.Layout;

namespace Playtest.Core.Projects;

/// <summary>
/// Everything saved in one project. Values never change in place: each edit returns a new
/// project, which is what makes undo simple. Art sources are app settings and are not here.
/// </summary>
public sealed record Project(Guid Id, string Name)
{
    public const int MaxCopiesPerAdd = 999;
    public const int MaxNameLength = 100;

    public ImmutableList<CardEntry> Cards { get; init; } = [];
    public ArtRef Back { get; init; } = ArtRef.PlainBack;
    public PaperSize Paper { get; init; } = PaperSize.Letter;
    public CutterProfile Cutter { get; init; } = CutterProfile.Default;

    public static Project Create(string name = "New project") => new(Guid.NewGuid(), CleanName(name));

    public int SheetCount => SheetLayout.SheetsNeeded(Cards.Count);

    public Project Rename(string name) => this with { Name = CleanName(name) };

    /// <summary>The same contents as a separate project.</summary>
    public Project CopyAs(string name) => this with { Id = Guid.NewGuid(), Name = CleanName(name) };

    public Project AddCards(string name, int copies = 1)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("Enter a card name.", nameof(name));
        if (copies is < 1 or > MaxCopiesPerAdd)
            throw new ArgumentOutOfRangeException(nameof(copies), $"Copies must be between 1 and {MaxCopiesPerAdd}.");
        return this with
        {
            Cards = Cards.AddRange(Enumerable.Range(0, copies).Select(_ => new CardEntry(Guid.NewGuid(), name))),
        };
    }

    public Project RemoveCard(Guid cardId) => this with { Cards = Cards.RemoveAll(c => c.Id == cardId) };

    /// <summary>Every copy of the same card, including the one asked about.</summary>
    public IReadOnlyList<CardEntry> CopiesOf(Guid cardId)
    {
        var name = Find(cardId).Name;
        return Cards.Where(c => IsSameCard(c, name)).ToArray();
    }

    /// <summary>True when changing every copy would overwrite art that differs between them.</summary>
    public bool CopiesHaveDifferentArt(Guid cardId) => CopiesOf(cardId).Select(c => c.Art).Distinct().Count() > 1;

    public Project SetArt(Guid cardId, ArtRef? art, bool allCopies = false)
    {
        var name = Find(cardId).Name;
        return this with
        {
            Cards = Cards.ConvertAll(c =>
                c.Id == cardId || (allCopies && IsSameCard(c, name)) ? c with { Art = art } : c),
        };
    }

    /// <summary>Gives art to the copies of a card that have none. Art already chosen is never replaced.</summary>
    public Project FillArt(string name, ArtRef art) => Cards.Exists(c => c.Art is null && IsSameCard(c, name))
        ? this with { Cards = Cards.ConvertAll(c => c.Art is null && IsSameCard(c, name) ? c with { Art = art } : c) }
        : this;

    /// <summary>Notes where fetched images are kept, on everything that uses this art. Choices don't change.</summary>
    public Project KeepFetched(ArtRef fetched)
    {
        var cards = Cards;
        for (var i = 0; i < cards.Count; i++)
        {
            var filled = cards[i] with { Art = Fill(cards[i].Art), Back = Fill(cards[i].Back) };
            if (filled != cards[i])
                cards = cards.SetItem(i, filled);
        }
        var next = this with { Cards = cards, Back = Fill(Back)! };
        return ReferenceEquals(cards, Cards) && next.Back == Back ? this : next;

        ArtRef? Fill(ArtRef? art) => fetched.IsSameArt(art)
            ? art! with { LibraryKey = fetched.LibraryKey ?? art.LibraryKey, PreviewKey = fetched.PreviewKey ?? art.PreviewKey }
            : art;
    }

    /// <summary>Notes that these images are no longer in the library. The art is still chosen, and can be fetched again.</summary>
    public Project ForgetImages(IReadOnlySet<string> keys)
    {
        var changed = false;
        var next = this with { Cards = Cards.ConvertAll(c => c with { Art = Strip(c.Art), Back = Strip(c.Back) }), Back = Strip(Back)! };
        return changed ? next : this;

        ArtRef? Strip(ArtRef? art)
        {
            var left = art?.WithoutImages(keys);
            changed |= !ReferenceEquals(left, art);
            return left;
        }
    }

    private CardEntry Find(Guid cardId) =>
        Cards.Find(c => c.Id == cardId) ?? throw new ArgumentException("That card is not in this project.", nameof(cardId));

    private static bool IsSameCard(CardEntry card, string name) =>
        string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase);

    private static string CleanName(string name)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("Enter a project name.", nameof(name));
        return name.Length <= MaxNameLength ? name : name[..MaxNameLength];
    }
}

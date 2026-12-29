using Playtest.Core.Images;
using Playtest.Core.Projects;

namespace Playtest.Core.Printing;

/// <param name="Copies">How many cards have this problem, or 0 for the shared back.</param>
public sealed record PrintWarning(string Name, int Copies, string Reason);

/// <summary>Finds cards that would print as a placeholder or a blurry preview.</summary>
public static class PrintCheck
{
    public static IReadOnlyList<PrintWarning> Cards(Project project, IImageLibrary library) =>
        Check(project.Cards.Select(c => (c.Name, c.Art)), library);

    public static IReadOnlyList<PrintWarning> Backs(Project project, IImageLibrary library)
    {
        var own = Check(project.Cards.Where(c => c.Back is not null).Select(c => ($"Back of {c.Name}", c.Back)), library);
        return project.Cards.Any(c => c.Back is null) && Problem(project.Back, library) is { } shared
            ? [new PrintWarning("Card back", 0, shared), .. own] : own;
    }

    private static PrintWarning[] Check(IEnumerable<(string Name, ArtRef? Art)> prints, IImageLibrary library) =>
    [
        .. prints
            .Select(p => (p.Name, Reason: Problem(p.Art, library)))
            .Where(p => p.Reason is not null)
            .GroupBy(p => (Name: p.Name.ToUpperInvariant(), p.Reason))
            .Select(g => new PrintWarning(g.First().Name, g.Count(), g.Key.Reason!)),
    ];

    private static string? Problem(ArtRef? art, IImageLibrary library) => art switch
    {
        null => "no art chosen",
        { IsReadyToPrint: false } => "full-size art hasn't been downloaded",
        { LibraryKey: { } key } when !library.Contains(key) => "its art file is missing",
        _ => null,
    };
}

using Playtest.Core.Images;
using Playtest.Core.Projects;

namespace Playtest.Core.Printing;

/// <param name="Copies">How many cards have this problem, or 0 for the shared back.</param>
public sealed record PrintWarning(string Name, int Copies, string Reason);

/// <summary>Finds cards that would print as a placeholder or a blurry preview.</summary>
public static class PrintCheck
{
    public static IReadOnlyList<PrintWarning> Cards(Project project, IImageLibrary library) =>
    [
        .. project.Cards
            .Select(c => (c.Name, Reason: Problem(c.Art, library)))
            .Where(c => c.Reason is not null)
            .GroupBy(c => (Name: c.Name.ToUpperInvariant(), c.Reason))
            .Select(g => new PrintWarning(g.First().Name, g.Count(), g.Key.Reason!)),
    ];

    public static IReadOnlyList<PrintWarning> Backs(Project project, IImageLibrary library) =>
        project.Cards.Any(c => c.Back is null) && Problem(project.Back, library) is { } shared
            ? [new PrintWarning("Card back", 0, shared), .. OwnBacks(project, library)]
            : OwnBacks(project, library);

    private static PrintWarning[] OwnBacks(Project project, IImageLibrary library) =>
    [
        .. project.Cards
            .Where(c => c.Back is not null)
            .Select(c => (c.Name, Reason: Problem(c.Back, library)))
            .Where(c => c.Reason is not null)
            .GroupBy(c => (Name: c.Name.ToUpperInvariant(), c.Reason))
            .Select(g => new PrintWarning($"Back of {g.First().Name}", g.Count(), g.Key.Reason!)),
    ];

    private static string? Problem(ArtRef? art, IImageLibrary library) => art switch
    {
        null => "no art chosen",
        { IsReadyToPrint: false } => "full-size art hasn't been downloaded",
        { LibraryKey: { } key } when !library.Contains(key) => "its art file is missing",
        _ => null,
    };
}

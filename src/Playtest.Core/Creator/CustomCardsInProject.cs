using Playtest.Core.Projects;

namespace Playtest.Core.Creator;

/// <param name="LibraryKey">The finished picture in the image library.</param>
public sealed record FinishedFace(Guid CardId, CustomFace Face, string LibraryKey, bool IsSecondFace = false)
{
    private const string SecondFace = "/2";

    public ArtRef Art => new(ArtKind.Custom, $"{CardId:D}{(IsSecondFace ? SecondFace : "")}", $"Made here: {Face.Title}", LibraryKey);

    /// <summary>Null if the art wasn't made from a saved card.</summary>
    public static (Guid CardId, bool IsSecondFace)? SourceOf(ArtRef art)
    {
        var isSecond = art.Key.EndsWith(SecondFace, StringComparison.Ordinal);
        return Guid.TryParse(isSecond ? art.Key[..^SecondFace.Length] : art.Key, out var id) ? (id, isSecond) : null;
    }

    internal CardEntry ApplyTo(CardEntry entry) => entry with
    {
        Name = string.IsNullOrWhiteSpace(Face.Name) ? Face.Title : Face.Name.Trim(), // a made-up card may only have a nickname
        Nickname = Face.HasNickname ? Face.Nickname!.Trim() : null,
        Art = Art,
    };
}

public static class CustomCardsInProject
{
    public static Project AddFinished(this Project project, IEnumerable<FinishedFace> faces, int copies)
    {
        if (copies is < 1 or > Project.MaxCopiesPerAdd)
            throw new ArgumentOutOfRangeException(nameof(copies), $"Copies must be between 1 and {Project.MaxCopiesPerAdd}.");
        return project with
        {
            Cards = project.Cards.AddRange(faces.SelectMany(f =>
                Enumerable.Range(0, copies).Select(_ => f.ApplyTo(new CardEntry(Guid.NewGuid(), f.Face.Name))))),
        };
    }

    /// <summary>Changes nothing if the card has since been removed.</summary>
    public static Project ReplaceWithFinished(this Project project, Guid entryId, FinishedFace face, bool allCopies = false)
    {
        var replaced = allCopies ? project.CopiesOf(entryId).Select(c => c.Id).ToHashSet() : [entryId];
        return project.Cards.Exists(c => c.Id == entryId)
            ? project with { Cards = [.. project.Cards.Select(c => replaced.Contains(c.Id) ? face.ApplyTo(c) : c)] }
            : project;
    }
}

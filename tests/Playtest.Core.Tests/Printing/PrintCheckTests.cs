using Playtest.Core.Images;
using Playtest.Core.Printing;
using Playtest.Core.Projects;

namespace Playtest.Core.Tests.Printing;

public class PrintCheckTests
{
    private static readonly ArtRef Ready = new(ArtKind.Drive, "a", "A", LibraryKey: "here");
    private static readonly ArtRef PreviewOnly = new(ArtKind.Drive, "a", "A", PreviewKey: "here");
    private static readonly ArtRef Lost = new(ArtKind.Drive, "a", "A", LibraryKey: "gone");

    private sealed class Library : IImageLibrary
    {
        public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
        public bool Contains(string key) => key == "here";
        public Stream OpenRead(string key) => throw new NotSupportedException();
        public bool Remove(string key) => throw new NotSupportedException();
    }

    [Fact]
    public void Cards_that_would_print_badly_are_listed_once_each_with_the_reason()
    {
        var project = Project.Create().AddCards("Forest", 3).AddCards("Island").AddCards("Swamp").AddCards("Plains");
        project = project
            .SetArt(project.Cards[0].Id, Ready)
            .SetArt(project.Cards[3].Id, PreviewOnly)
            .SetArt(project.Cards[4].Id, Lost)
            .SetArt(project.Cards[5].Id, ArtRef.PlainBack);

        var warnings = PrintCheck.Cards(project, new Library());

        Assert.Equal([("Forest", 2), ("Island", 1), ("Swamp", 1)], warnings.Select(w => (w.Name, w.Copies)));
        Assert.Equal(3, warnings.Select(w => w.Reason).Distinct().Count());
    }

    [Fact]
    public void The_shared_back_is_checked_only_if_a_card_uses_it()
    {
        var project = Project.Create().AddCards("Forest") with { Back = PreviewOnly };
        Assert.Equal("Card back", Assert.Single(PrintCheck.Backs(project, new Library())).Name);

        project = project with { Cards = [project.Cards[0] with { Back = Lost }] };
        Assert.Equal("Back of Forest", Assert.Single(PrintCheck.Backs(project, new Library())).Name);
    }
}

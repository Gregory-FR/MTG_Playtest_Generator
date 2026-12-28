using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Core.Layout;

namespace Playtest.Core.Tests.Projects;

public class ProjectTests
{
    private static readonly ArtRef ArtA = new(ArtKind.Drive, "a", "Artist A");
    private static readonly ArtRef ArtB = new(ArtKind.Drive, "b", "Artist B");

    [Fact]
    public void Copies_are_separate_cards()
    {
        var project = Project.Create().AddCards(" Forest ", 4);

        Assert.Equal(4, project.Cards.Select(c => c.Id).Distinct().Count());
        Assert.All(project.Cards, c => Assert.Equal("Forest", c.Name));
    }

    [Fact]
    public void Changing_art_can_affect_one_copy_or_all()
    {
        var project = Project.Create().AddCards("Forest", 3).AddCards("forest").AddCards("Island");
        var first = project.Cards[0].Id;

        var one = project.SetArt(first, ArtA);
        Assert.Equal([ArtA, null, null, null, null], one.Cards.Select(c => c.Art));
        Assert.True(one.CopiesHaveDifferentArt(first));

        var all = one.SetArt(first, ArtB, allCopies: true);
        Assert.Equal([ArtB, ArtB, ArtB, ArtB, null], all.Cards.Select(c => c.Art));
        Assert.False(all.CopiesHaveDifferentArt(first));
        Assert.Equal(4, all.CopiesOf(first).Count);
    }

    [Fact]
    public void Removing_a_card_leaves_the_other_copies()
    {
        var project = Project.Create().AddCards("Forest", 2);

        Assert.Equal([project.Cards[1]], project.RemoveCard(project.Cards[0].Id).Cards);
    }

    [Fact]
    public void Bad_input_is_refused()
    {
        var project = Project.Create();

        Assert.Throws<ArgumentException>(() => project.AddCards("  "));
        Assert.Throws<ArgumentOutOfRangeException>(() => project.AddCards("Forest", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => project.AddCards("Forest", 1000));
        Assert.Throws<ArgumentException>(() => project.Rename(" "));
        Assert.Throws<ArgumentException>(() => project.SetArt(Guid.NewGuid(), ArtA));
    }

    [Fact]
    public void A_copy_of_a_project_is_independent()
    {
        var project = Project.Create("Deck").AddCards("Forest");
        var copy = project.CopyAs("Deck 2");

        Assert.NotEqual(project.Id, copy.Id);
        Assert.Equal(project.Cards, copy.Cards);
    }

    [Fact]
    public void New_projects_start_from_the_app_settings()
    {
        var settings = new AppSettings { DefaultBack = ArtA, DefaultPaper = PaperSize.A4 };

        var project = settings.NewProject();

        Assert.Equal(ArtA, project.Back);
        Assert.Equal(PaperSize.A4, project.Paper);
    }
}

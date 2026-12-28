using System.Text.Json.Nodes;
using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Services.Storage;

namespace Playtest.Services.Tests.Storage;

public sealed class JsonProjectStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly JsonProjectStore _store;
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public JsonProjectStoreTests() => _store = new JsonProjectStore(_folder.Path);

    public void Dispose() => _folder.Dispose();

    private static Project FullProject()
    {
        var art = new ArtRef(ArtKind.Drive, "file-id", "Æther \"Borderless\" 日本語", new string('a', 64));
        var project = Project.Create("Brother's deck: <1/2>").AddCards("Stomping Ground", 2).AddCards("Forest");
        project = project.SetArt(project.Cards[0].Id, art);
        return project with
        {
            Cards = project.Cards.SetItem(2, project.Cards[2] with { Nickname = "Home", Back = art }),
            Back = art with { Key = "back" },
            Paper = PaperSize.A4,
            Cutter = new CutterProfile
            {
                BleedMm = 2,
                PrintGuillotineMarks = false,
                PrintCentreMarks = true,
                PrintDieCorners = true,
                Correction = new PrinterCorrection(1.01, 1 / 1.003),
            },
        };
    }

    private static void AssertSame(Project expected, Project actual)
    {
        Assert.Equal(expected.Cards, actual.Cards);
        Assert.Equal(expected, actual with { Cards = expected.Cards }); // every other field
    }

    [Fact]
    public async Task A_saved_project_reopens_exactly_as_it_was()
    {
        var project = FullProject();
        await _store.SaveAsync(project, Cancel);

        AssertSame(project, await new JsonProjectStore(_folder.Path).LoadAsync(project.Id, Cancel));
    }

    [Fact]
    public async Task Saving_again_replaces_the_old_version_and_leaves_no_stray_files()
    {
        var project = FullProject();
        await _store.SaveAsync(project, Cancel);
        await _store.SaveAsync(project.Rename("Renamed"), Cancel);

        Assert.Single(_folder.Files);
        Assert.Equal("Renamed", (await _store.LoadAsync(project.Id, Cancel)).Name);
    }

    [Fact]
    public async Task Recovery_never_touches_the_saved_project()
    {
        var project = FullProject();
        await _store.SaveAsync(project, Cancel);
        await _store.SaveRecoveryAsync(project.Rename("Unsaved"), Cancel);

        Assert.Equal(project.Name, (await _store.LoadAsync(project.Id, Cancel)).Name);
        Assert.Equal("Unsaved", (await _store.LoadRecoveryAsync(Cancel))!.Name);

        await _store.SaveAsync(project, Cancel);
        Assert.Null(await _store.LoadRecoveryAsync(Cancel));
    }

    [Fact]
    public async Task Duplicating_keeps_the_original_and_any_unsaved_work()
    {
        var project = FullProject();
        await _store.SaveAsync(project, Cancel);
        await _store.SaveRecoveryAsync(project, Cancel);

        await _store.SaveCopyAsync(project, "Second deck", Cancel);

        var list = await _store.ListAsync(Cancel);
        Assert.Equal(2, list.Count);
        AssertSame(project, await _store.LoadAsync(project.Id, Cancel));
        var copy = await _store.LoadAsync(list.Single(p => p.Name == "Second deck").Id, Cancel);
        Assert.Equal(project.Cards, copy.Cards);
        Assert.NotNull(await _store.LoadRecoveryAsync(Cancel));
    }

    [Fact]
    public async Task The_list_is_newest_first_and_shows_damaged_files()
    {
        var older = Project.Create("Older");
        var newer = Project.Create("Newer").AddCards("Forest", 5);
        await _store.SaveAsync(older, Cancel);
        await _store.SaveAsync(newer, Cancel);
        File.SetLastWriteTimeUtc(PathOf(older.Id), DateTime.UtcNow.AddDays(-2));
        var broken = Guid.NewGuid();
        await File.WriteAllTextAsync(PathOf(broken), "{ not json", Cancel);
        File.SetLastWriteTimeUtc(PathOf(broken), DateTime.UtcNow.AddDays(-3));

        var list = await _store.ListAsync(Cancel);

        Assert.Equal([newer.Id, older.Id, broken], list.Select(p => p.Id));
        Assert.Equal(5, list[0].CardCount);
        Assert.NotNull(list[2].Problem);
        Assert.Null(list[0].Problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"content":null}""")]
    [InlineData("""{"version":"one","content":{}}""")]
    [InlineData("""{"version":1,"content":{"name":"No id"}}""")]
    [InlineData("""{"version":1,"content":{"id":"11111111-1111-1111-1111-111111111111","name":"Hole","cards":[null]}}""")]
    [InlineData("""{"version":1,"content":{"id":"11111111-1111-1111-1111-111111111111","name":"No list","cards":null}}""")]
    public async Task Damaged_files_give_a_clear_error(string contents)
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(id))!);
        await File.WriteAllTextAsync(PathOf(id), contents, Cancel);

        await Assert.ThrowsAsync<SavedFileException>(() => _store.LoadAsync(id, Cancel));
    }

    [Fact]
    public async Task Files_from_a_newer_app_and_impossible_settings_are_refused()
    {
        var project = FullProject();
        await _store.SaveAsync(project, Cancel);

        await Edit(project.Id, json => json["version"] = 99);
        var newer = await Assert.ThrowsAsync<SavedFileException>(() => _store.LoadAsync(project.Id, Cancel));
        Assert.Contains("newer version", newer.Message);

        await Edit(project.Id, json => { json["version"] = 1; json["content"]!["cutter"]!["bleedMm"] = 400; });
        await Assert.ThrowsAsync<SavedFileException>(() => _store.LoadAsync(project.Id, Cancel));
    }

    [Fact]
    public async Task Deleting_removes_only_that_project()
    {
        var (keep, remove) = (FullProject(), FullProject());
        await _store.SaveAsync(keep, Cancel);
        await _store.SaveAsync(remove, Cancel);

        await _store.DeleteAsync(remove.Id, Cancel);

        Assert.Equal(keep.Id, Assert.Single(await _store.ListAsync(Cancel)).Id);
        await Assert.ThrowsAsync<SavedFileException>(() => _store.LoadAsync(remove.Id, Cancel));
    }

    [Fact]
    public async Task A_fresh_install_has_nothing_to_list_or_recover()
    {
        var store = new JsonProjectStore(Path.Combine(_folder.Path, "not-created-yet"));

        Assert.Empty(await store.ListAsync(Cancel));
        Assert.Null(await store.LoadRecoveryAsync(Cancel));
        await store.DiscardRecoveryAsync(Cancel);
        await store.DeleteAsync(Guid.NewGuid(), Cancel);
        await store.SaveAsync(FullProject(), Cancel);
    }

    private string PathOf(Guid id) => Path.Combine(_folder.Path, "Projects", $"{id}.json");

    private async Task Edit(Guid id, Action<JsonNode> change)
    {
        var json = JsonNode.Parse(await File.ReadAllTextAsync(PathOf(id), Cancel))!;
        change(json);
        await File.WriteAllTextAsync(PathOf(id), json.ToJsonString(), Cancel);
    }
}

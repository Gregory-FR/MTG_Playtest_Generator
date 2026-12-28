using Playtest.Core.Layout;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Services.Storage;

namespace Playtest.Services.Tests.Storage;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Sources_and_defaults_survive_a_restart_in_order()
    {
        var settings = new AppSettings
        {
            Sources = [new("folder-2", "Second", ArtSourceKind.ArtOnly), new("folder-1", "First", ArtSourceKind.FinishedCards)],
            DefaultPaper = PaperSize.A4,
            DefaultCutter = new CutterProfile { BleedMm = 1 },
        };
        await new JsonSettingsStore(_folder.Path).SaveAsync(settings, Cancel);

        var loaded = await new JsonSettingsStore(_folder.Path).LoadAsync(Cancel);

        Assert.Equal(settings.Sources, loaded.Sources);
        Assert.Equal(settings, loaded with { Sources = settings.Sources });
    }

    [Fact]
    public async Task Settings_from_before_backs_could_be_uploaded_still_load()
    {
        await File.WriteAllTextAsync(Path.Combine(_folder.Path, "settings.json"), """
            {
              "version": 1,
              "content": {
                "sources": [{ "driveFolderId": "folder-1", "name": "First", "kind": "FinishedCards" }],
                "defaultBack": { "kind": "BuiltIn", "key": "plain-back", "label": "Plain back" }
              }
            }
            """, Cancel);
        var store = new JsonSettingsStore(_folder.Path);

        var loaded = await store.LoadAsync(Cancel);
        Assert.Empty(loaded.UploadedBacks);
        Assert.Equal("First", Assert.Single(loaded.Sources).Name);

        var back = new ArtRef(ArtKind.Upload, "k", "Mine", new string('a', 64));
        await store.SaveAsync(loaded with { UploadedBacks = [back] }, Cancel);
        Assert.Equal([back], (await store.LoadAsync(Cancel)).UploadedBacks);
    }

    [Fact]
    public async Task First_run_uses_defaults() =>
        Assert.Equal(new AppSettings(), await new JsonSettingsStore(_folder.Path).LoadAsync(Cancel));

    [Fact]
    public async Task A_damaged_file_is_reported_and_kept()
    {
        var path = Path.Combine(_folder.Path, "settings.json");
        await File.WriteAllTextAsync(path, "{ broken", Cancel);

        await Assert.ThrowsAsync<SavedFileException>(() => new JsonSettingsStore(_folder.Path).LoadAsync(Cancel));
        Assert.Equal("{ broken", await File.ReadAllTextAsync(path, Cancel));
    }

    [Fact]
    public async Task Sources_are_never_written_into_a_project()
    {
        var project = new AppSettings { Sources = [new("secret-folder", "Mine", ArtSourceKind.ArtOnly)] }.NewProject();
        await new JsonProjectStore(_folder.Path).SaveAsync(project, Cancel);

        Assert.DoesNotContain("secret-folder", await File.ReadAllTextAsync(Assert.Single(_folder.Files), Cancel));
    }
}

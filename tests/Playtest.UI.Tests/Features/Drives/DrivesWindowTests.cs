using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.Features.Drives;
using Playtest.UI.State;
using Playtest.UI.Tests.TestSupport;

namespace Playtest.UI.Tests.Features.Drives;

internal sealed class FakeDrives : IDriveSources
{
    public Dictionary<string, DriveIndex> Online { get; } = [];
    public Dictionary<string, DriveIndex> Saved { get; } = [];
    public bool Wait { get; set; }

    public async Task<DriveIndex> ReadAsync(string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default)
    {
        if (Wait) await Task.Delay(Timeout.Infinite, cancel);
        return Online.TryGetValue(folderId, out var index) ? index : throw new OutsideServiceException("That folder is private.");
    }

    public Task SaveAsync(DriveIndex index, CancellationToken cancel = default)
    {
        Saved[index.FolderId] = index;
        return Task.CompletedTask;
    }

    public Task<DriveIndex?> LoadAsync(string folderId, CancellationToken cancel = default) => Task.FromResult(Saved.GetValueOrDefault(folderId));

    public async Task<(DriveIndex Index, DriveChanges Changes)> CheckAsync(string folderId, IProgress<DriveProgress>? progress = null, CancellationToken cancel = default)
    {
        var now = await ReadAsync(folderId, progress, cancel);
        var before = Saved[folderId];
        Saved[folderId] = now;
        return (now, DriveChanges.Between(before, now));
    }

    public Task ForgetAsync(string folderId, CancellationToken cancel = default)
    {
        Saved.Remove(folderId);
        return Task.CompletedTask;
    }
}

public sealed class DrivesWindowTests : BunitContext
{
    private readonly FakeSettings _settings = new();
    private readonly FakeDrives _drives = new();
    private readonly Workspace _workspace;

    public DrivesWindowTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IDriveSources>(_drives);
        _workspace = new Workspace(new FakeProjects(), _settings);
        _drives.Online["folder-0001"] = Drive("folder-0001", "Paintings", "Mossy Hollow (Ada Brushwell).png", "Ember Warden (Rue Marrow).jpg", "Read me.txt");
        _drives.Online["folder-0002"] = Drive("folder-0002", "Cards", "Mossy Hollow (Neon).png");
    }

    private static DriveIndex Drive(string id, string name, params string[] files) => new(id, name, DateTimeOffset.UnixEpoch)
    {
        Files = [.. files.Select(f => new DriveFile($"id-{f.GetHashCode()}-xxxxxx", f, "", ArtFileName.IsUsableImage(f) ? DriveFileKind.Image : DriveFileKind.Other))],
        SkippedFolders = 1,
    };

    private async Task<IRenderedComponent<DrivesWindow>> Open(params string[] added)
    {
        foreach (var id in added)
        {
            _drives.Saved[id] = _drives.Online[id];
            _settings.Settings = _settings.Settings with { Sources = _settings.Settings.Sources.Add(new ArtSource(id, _drives.Online[id].Name, ArtSourceKind.FinishedCards)) };
        }
        await _workspace.StartAsync();
        return Render<DrivesWindow>(p => p.Add(w => w.Workspace, _workspace));
    }

    private static IElement Button(IRenderedComponent<DrivesWindow> window, string text) => window.FindAll("button").First(b => b.TextContent.Trim() == text);

    private static void Paste(IRenderedComponent<DrivesWindow> window, string link)
    {
        window.Find("form input").Input(link);
        window.Find("form").Submit();
    }

    private static string Message(IRenderedComponent<DrivesWindow> window) => window.Find("[role=status]").TextContent;

    [Fact]
    public async Task A_pasted_link_is_read_shown_and_only_then_added()
    {
        var window = await Open();
        Paste(window, "https://drive.google.com/drive/folders/folder-0001?usp=sharing");

        Assert.Empty(_settings.Settings.Sources);
        Assert.Contains("2 usable images", window.Markup);
        Assert.Equal(["Mossy Hollow (Ada Brushwell).png", "Mossy Hollow", "Ada Brushwell"], window.FindAll("tbody tr")[0].Children.Select(c => c.TextContent));
        Assert.Contains("art only", window.Markup);

        window.Find("form").Submit();

        Assert.Equal([new ArtSource("folder-0001", "Paintings", ArtSourceKind.ArtOnly)], _settings.Settings.Sources);
        Assert.Contains("folder-0001", _drives.Saved.Keys);
        Assert.Contains("2 usable, 1 skipped", window.Find(".drive-list").TextContent);
    }

    [Fact]
    public async Task Bad_private_and_repeated_links_are_explained()
    {
        var window = await Open("folder-0001");
        Paste(window, "https://example.com");
        Assert.Contains("isn't to Google Drive", Message(window));
        Paste(window, "folder-0001");
        Assert.Contains("already in your list", Message(window));
        Paste(window, "folder-9999");
        Assert.Contains("private", Message(window));
        Assert.Single(_settings.Settings.Sources);
    }

    [Fact]
    public async Task Reading_can_be_cancelled()
    {
        _drives.Wait = true;
        var window = await Open();
        Paste(window, "folder-0001");
        Button(window, "Cancel").Click();
        window.WaitForAssertion(() => Assert.Contains("Stopped", Message(window)));
    }

    [Fact]
    public async Task Order_and_kind_can_be_changed()
    {
        var window = await Open("folder-0001", "folder-0002");
        Assert.True(window.Find("[aria-label='Move Paintings up']").HasAttribute("disabled"));

        window.Find("[aria-label='Move Cards up']").Click();
        window.Find("[aria-label='What Cards holds']").Change("ArtOnly");

        Assert.Equal([("Cards", ArtSourceKind.ArtOnly), ("Paintings", ArtSourceKind.FinishedCards)], _settings.Settings.Sources.Select(s => (s.Name, s.Kind)));
    }

    [Fact]
    public async Task Checking_again_reports_changes_and_marks_a_broken_Drive()
    {
        var window = await Open("folder-0002");
        _drives.Online["folder-0002"] = Drive("folder-0002", "Cards", "Mossy Hollow (Neon).png", "Tide Oracle.png");
        Button(window, "Check for new art").Click();
        Assert.Contains("1 added, 0 removed", Message(window));
        Assert.Contains("Tide Oracle", Message(window));

        _drives.Online.Clear();
        Button(window, "Check for new art").Click();
        Assert.Contains("private", window.Find(".drive-list .broken").TextContent);
        Assert.Single(_settings.Settings.Sources);
    }

    [Fact]
    public async Task Removing_asks_first_and_says_Google_Drive_is_untouched()
    {
        var window = await Open("folder-0001");
        Button(window, "Remove").Click();
        Assert.Contains("Nothing in Google Drive changes", window.Markup);
        Button(window, "Keep").Click();
        Assert.Single(_settings.Settings.Sources);

        Button(window, "Remove").Click();
        Button(window, "Remove").Click();
        Assert.Empty(_settings.Settings.Sources);
        Assert.Empty(_drives.Saved);
    }

    [Fact]
    public async Task An_owners_note_is_an_address_to_copy_not_a_link()
    {
        var window = await Open("folder-0001");
        Assert.Contains("Read me.txt", window.Find(".drive-note").TextContent);
        Assert.StartsWith("https://drive.google.com/open?id=", window.Find(".drive-note input").GetAttribute("value"));
        Assert.Empty(window.FindAll("a"));
    }

    [Fact]
    public async Task Damaged_settings_are_not_overwritten_by_adding_a_Drive()
    {
        _settings.IsDamaged = true;
        var window = await Open();
        Paste(window, "folder-0001");
        window.Find("form").Submit();

        Assert.Equal(0, _settings.Saves);
        Assert.Contains("can't be changed", Message(window));
        Assert.Empty(_workspace.Settings.Sources);
    }
}

using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.UI.Features;

namespace Playtest.UI.Tests;

public sealed class ArtCleanupTests : IDisposable
{
    private sealed class Library : IImageLibrary
    {
        public List<string> Removed { get; } = [];
        public bool IsBusy { get; set; }
        public SemaphoreSlim Deletions { get; } = new(0);
        public Task<string> AddAsync(Stream untrusted, CancellationToken cancel = default) => throw new NotSupportedException();
        public bool Contains(string key) => key != NotOurs && !Removed.Contains(key);
        public Stream OpenRead(string key) => throw new NotSupportedException();
        public bool Remove(string key)
        {
            if (key == NotOurs) throw new ArgumentException("That is not an image key.");
            if (IsBusy) return false;
            Removed.Add(key);
            Deletions.Release();
            return true;
        }
    }

    private sealed class Downloaded(params string[] keys) : IDownloadedImages
    {
        public IReadOnlyCollection<string> TakeFromBefore() => keys;
    }

    private const string NotOurs = "not a key";
    private static readonly string OwnPicture = new('c', 64);

    private readonly FakeProjects _projects = new();
    private readonly FakeSettings _settings = new();
    private readonly Library _library = new();
    private readonly Creator.FakeCards _made = new();
    private readonly FakeFinder _web = new(ArtKind.Scryfall);
    private readonly StillClock _clock = new();
    private readonly Workspace _workspace;
    private readonly ArtPreviews _previews;
    private readonly ArtCleanup _cleanup;

    public ArtCleanupTests()
    {
        _workspace = new Workspace(_projects, _settings);
        _previews = new ArtPreviews([_web]);
        _cleanup = new ArtCleanup(_workspace, _projects, _library, _previews, [_made], [new Downloaded("a-full", "left-behind")], _clock);
    }

    public void Dispose() => _cleanup.Dispose();

    private static ArtRef Art(string key, ArtKind kind = ArtKind.Scryfall) => new(kind, key, key, $"{key}-full", $"{key}-small");

    private async Task StartWith(ArtRef art, int copies = 1)
    {
        await _workspace.EditAsync(p => p.AddCards("Mossy Hollow", copies));
        await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, art, allCopies: true));
    }

    private async Task Swap(ArtRef art, int card = 0, bool allCopies = false)
    {
        await _workspace.EditAsync(p => p.SetArt(p.Cards[card].Id, art, allCopies));
        await _cleanup.CleanAsync();
    }

    [Fact]
    public async Task The_old_pictures_are_deleted_and_undo_knows_to_fetch_them_again()
    {
        await StartWith(Art("a"));
        await Swap(Art("b"));
        Assert.Equal(["a-full", "a-small"], _library.Removed.Order());

        await _workspace.UndoAsync();
        var back = _workspace.Project.Cards[0].Art!;
        Assert.Equal(("a", null, null), (back.Key, back.LibraryKey, back.PreviewKey));
        Assert.Null(_previews.Known(Art("a")).PreviewKey); // the open popup may still remember where it was
        Assert.NotNull((await _previews.GetAsync(back, TestContext.Current.CancellationToken)).Art.PreviewKey);
        Assert.Equal(["a"], _web.Previews);
    }

    [Fact]
    public async Task A_picture_another_copy_still_has_is_kept_until_that_one_changes_too()
    {
        await StartWith(Art("a"), copies: 2);
        await Swap(Art("b"));
        Assert.Empty(_library.Removed);
        await Swap(Art("b"), card: 1);
        Assert.Equal(2, _library.Removed.Count);
    }

    [Fact]
    public async Task A_saved_project_keeps_its_pictures_until_the_change_is_saved()
    {
        await StartWith(Art("a"));
        await _workspace.SaveAsync();
        await Swap(Art("b"));
        Assert.Empty(_library.Removed);
        await _workspace.SaveAsync();
        await _cleanup.CleanAsync();
        Assert.Equal(2, _library.Removed.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_deleted_while_a_saved_file_cannot_be_read(bool isRecovery)
    {
        await StartWith(Art("a"));
        var damaged = Project.Create("Damaged");
        if (isRecovery) _projects.RecoveryIsDamaged = true;
        else (_projects.Saved[damaged.Id], _) = (damaged, _projects.Damaged.Add(damaged.Id));
        await Swap(Art("b"));
        Assert.Empty(_library.Removed);
    }

    [Theory]
    [InlineData("a card")]
    [InlineData("a card's own back")]
    [InlineData("the project's back")]
    [InlineData("undo")]
    [InlineData("redo")]
    [InlineData("a saved project")]
    [InlineData("unsaved work")]
    [InlineData("a card made here")]
    [InlineData("the second face of a card made here")]
    [InlineData("the back for new projects")]
    [InlineData("a back uploaded earlier")]
    public async Task A_picture_is_kept_when_the_only_thing_that_uses_it_is(string place)
    {
        var mine = new ArtRef(ArtKind.Upload, "a", "Mine", "a-full");
        var project = Project.Create().AddCards("Mossy Hollow");
        var withIt = project.SetArt(project.Cards[0].Id, mine);
        var made = CustomCard.Create();
        var face = made.Front with { ArtKey = "a-full" };
        await _workspace.EditAsync(p => p.AddCards("Mossy Hollow"));
        switch (place)
        {
            case "a card": await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, mine)); break;
            case "a card's own back": await _workspace.EditAsync(p => p with { Cards = [p.Cards[0] with { Back = mine }] }); break;
            case "the project's back": await _workspace.EditAsync(p => p with { Back = mine }); break;
            case "undo":
                await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, mine));
                await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, null));
                break;
            case "redo":
                await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, mine));
                await _workspace.UndoAsync();
                break;
            case "a saved project": _projects.Saved[withIt.Id] = withIt; break;
            case "a card made here": _made.Saved[made.Id] = made with { Front = face }; break;
            case "the second face of a card made here": _made.Saved[made.Id] = made with { Back = face }; break;
            case "the back for new projects" or "a back uploaded earlier":
                _settings.Settings = place == "a back uploaded earlier" ? new() { UploadedBacks = [mine] } : new() { DefaultBack = mine };
                _projects.Recovery = project; // so the project itself has another back
                await _workspace.StartAsync();
                break;
        }
        // The open project is backed up as well, which would hide that nothing else protects it.
        _projects.Recovery = place == "unsaved work" ? withIt : null;

        await _cleanup.StartAsync();
        await _cleanup.CleanAsync();
        Assert.Equal(["left-behind"], _library.Removed);
    }

    [Theory]
    [InlineData(ArtKind.Upload)]
    [InlineData(ArtKind.Custom)]
    public async Task Pictures_that_could_not_be_fetched_again_are_never_deleted(ArtKind kind)
    {
        await StartWith(Art("mine", kind));
        await Swap(Art("b"));
        Assert.Empty(_library.Removed);
    }

    [Fact]
    public async Task A_persons_own_picture_inside_a_real_frame_is_kept()
    {
        await StartWith(new ArtRef(ArtKind.Scryfall, "same", "Same", OwnPicture));
        await Swap(new ArtRef(ArtKind.Frame, $"style|own:{OwnPicture}||Mossy Hollow|", "Frame", null, "drawn"));
        await Swap(Art("b"));
        Assert.Equal(["drawn"], _library.Removed); // it can be drawn again, but only from the picture
    }

    private async Task<string> LookAt(string key) =>
        (await _previews.GetAsync(new ArtRef(ArtKind.Scryfall, key, key), TestContext.Current.CancellationToken)).Art.PreviewKey!;

    [Fact]
    public async Task Pictures_only_looked_at_go_once_the_choosing_is_over()
    {
        await StartWith(Art("a"));
        _cleanup.IsChoosing = true;
        var seen = await LookAt("x");
        await LookAt("y");
        await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, new ArtRef(ArtKind.Scryfall, "y", "y"))); // its picture isn't noted yet
        await _cleanup.CleanAsync();
        Assert.DoesNotContain(seen, _library.Removed);

        _library.Removed.Clear();
        _cleanup.IsChoosing = false;
        await _cleanup.CleanAsync();
        Assert.Equal([seen], _library.Removed);
        await LookAt("x");
        Assert.Equal(["x", "y", "x"], _web.Previews); // fetched again when it is wanted again
    }

    [Fact]
    public async Task Nothing_is_deleted_while_a_card_is_being_made()
    {
        await LookAt("x");
        _cleanup.IsMaking = true;
        await _cleanup.CleanAsync();
        Assert.Empty(_library.Removed);
        _cleanup.IsMaking = false;
        await _cleanup.CleanAsync();
        Assert.Single(_library.Removed);
    }

    [Fact]
    public async Task Nothing_is_deleted_if_making_a_card_begins_while_the_saved_files_are_read()
    {
        await StartWith(Art("a"));
        await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, Art("b")));
        var slow = _projects.Hold = new TaskCompletionSource();
        var cleaning = _cleanup.CleanAsync();
        _cleanup.IsMaking = true;
        slow.SetResult();
        await cleaning;
        Assert.Empty(_library.Removed);
    }

    private Task NextDeletion() => _library.Deletions.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Cleaning_starts_by_itself_a_moment_after_the_last_change()
    {
        await StartWith(Art("a"));
        await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, Art("b")));
        _clock.Advance(TimeSpan.FromSeconds(4));
        await _workspace.EditAsync(p => p.SetArt(p.Cards[0].Id, Art("c"))); // the wait begins afresh
        _clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Empty(_library.Removed);
        Assert.Equal(1, _clock.Waiting);

        _clock.Advance(TimeSpan.FromSeconds(1));
        for (var i = 0; i < 4; i++) await NextDeletion();
        Assert.Equal(["a-full", "a-small", "b-full", "b-small"], _library.Removed.Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cleaning_starts_by_itself_once_the_choosing_or_making_is_over(bool isMaking)
    {
        Set(true);
        var seen = await LookAt("x");
        Assert.Equal(0, _clock.Waiting);
        Set(false);
        _clock.Advance(TimeSpan.FromSeconds(5));
        await NextDeletion();
        Assert.Equal([seen], _library.Removed);

        void Set(bool on)
        {
            if (isMaking) _cleanup.IsMaking = on;
            else _cleanup.IsChoosing = on;
        }
    }

    [Fact]
    public async Task A_key_that_is_not_ours_in_a_shared_project_does_not_stop_the_cleaning()
    {
        await StartWith(Art("a") with { PreviewKey = NotOurs });
        await Swap(Art("b"));
        await _workspace.UndoAsync();
        Assert.Equal(["a-full"], _library.Removed);
        Assert.False(_workspace.Project.Cards[0].Art!.IsReadyToPrint);
    }

    [Fact]
    public async Task What_was_left_behind_last_time_goes_unless_it_is_used()
    {
        await StartWith(Art("a"));
        await _cleanup.StartAsync();
        await _cleanup.CleanAsync();
        Assert.Equal(["left-behind"], _library.Removed);
    }

    [Fact]
    public async Task A_picture_that_is_being_read_is_deleted_later()
    {
        await StartWith(Art("a"));
        _library.IsBusy = true;
        await Swap(Art("b"));
        Assert.NotNull(_workspace.OtherSteps.Last().Cards[0].Art!.LibraryKey);
        _library.IsBusy = false;
        await _cleanup.CleanAsync();
        Assert.Equal(2, _library.Removed.Count);
    }
}

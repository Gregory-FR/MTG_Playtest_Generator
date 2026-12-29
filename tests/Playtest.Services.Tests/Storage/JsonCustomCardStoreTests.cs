using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Creator.Frames;
using Playtest.Services.Images;
using Playtest.Services.Registration;
using Playtest.Services.Storage;

namespace Playtest.Services.Tests.Storage;

public sealed class JsonCustomCardStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly JsonCustomCardStore _store;
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public JsonCustomCardStoreTests() => _store = new JsonCustomCardStore(_folder.Path);

    public void Dispose() => _folder.Dispose();

    private static CustomCard FullCard() => CustomCard.Create() with
    {
        Front = new CustomFace
        {
            Name = "Æther \"Queen\" <1/2>", Nickname = "Gran", ManaCost = "{2}{G/U}", TypeLine = "Creature — Elf", RulesText = "One.\nTwo.",
            FlavorText = "日本語", Power = "1", Toughness = "*", Loyalty = "3", Defense = "4", Artist = "Me", Colour = CardColour.Gold,
            Style = FrameStyleIds.Borderless, ArtKey = new string('a', 64), Crop = new ArtCrop(1.0 / 3 + 1, .1, .9),
        },
        Back = new CustomFace { Name = "Other side", Nickname = "" },
    };

    private string PathOf(Guid id) => Path.Combine(_folder.Path, "Cards", $"{id:D}.json");

    [Fact]
    public async Task A_saved_card_reopens_exactly_as_it_was_and_saving_again_replaces_it()
    {
        var card = FullCard();
        await _store.SaveAsync(card, Cancel);
        Assert.Equal(card, await new JsonCustomCardStore(_folder.Path).LoadAsync(card.Id, Cancel));

        await _store.SaveAsync(card with { Back = null }, Cancel);
        Assert.Null((await _store.LoadAsync(card.Id, Cancel)).Back);
        Assert.Single(_folder.Files);
    }

    [Fact]
    public async Task The_list_is_newest_first_and_shows_damaged_files()
    {
        Assert.Empty(await _store.ListAsync(Cancel));
        var (older, newer) = (FullCard(), FullCard() with { Front = new CustomFace { TypeLine = "Instant" } });
        await _store.SaveAsync(older, Cancel);
        await _store.SaveAsync(newer, Cancel);
        File.SetLastWriteTimeUtc(PathOf(older.Id), DateTime.UtcNow.AddDays(-1));
        var broken = Guid.NewGuid();
        await File.WriteAllTextAsync(PathOf(broken), """{"version":1,"content":{"id":"11111111-1111-1111-1111-111111111111","front":null}}""", Cancel);
        File.SetLastWriteTimeUtc(PathOf(broken), DateTime.UtcNow.AddDays(-2));

        var list = await _store.ListAsync(Cancel);

        Assert.Equal([newer.Id, older.Id, broken], list.Select(c => c.Id));
        Assert.Equal([("Unnamed card", "Instant"), ("Gran", "Creature — Elf")], list.Take(2).Select(c => (c.Name, c.TypeLine)));
        Assert.NotNull(list[2].Problem);
        await Assert.ThrowsAsync<SavedFileException>(() => _store.LoadAsync(broken, Cancel));
    }

    [Fact]
    public async Task Deleting_a_card_removes_only_that_card()
    {
        var (keep, remove) = (FullCard(), FullCard());
        await _store.SaveAsync(keep, Cancel);
        await _store.SaveAsync(remove, Cancel);
        await _store.DeleteAsync(remove.Id, Cancel);
        await _store.DeleteAsync(remove.Id, Cancel); // twice is harmless

        Assert.Equal(keep.Id, Assert.Single(await _store.ListAsync(Cancel)).Id);
    }

    [Fact]
    public async Task A_finished_card_passes_the_image_checks_and_outlives_its_library_entry()
    {
        var library = new FileImageLibrary(Path.Combine(_folder.Path, "Library"), new WorkerImageSanitizer());
        var renderer = new CustomCardRenderer(library, new FrameStyles([new BorderlessFrame()]));
        var card = FullCard();
        await _store.SaveAsync(card, Cancel);
        var drawn = await renderer.DrawAsync(card.Front, ICustomCardRenderer.PrintDpi, Cancel);

        var key = await library.AddAsync(new MemoryStream(drawn.Png), Cancel);
        var project = Project.Create().AddFinished([new(card.Id, card.Front, key)], 1);
        await _store.DeleteAsync(card.Id, Cancel);

        using var stored = library.OpenRead(project.Cards[0].Art!.LibraryKey!);
        var header = new byte[64];
        await stored.ReadExactlyAsync(header, Cancel);
        Assert.Equal(new ImageHeader(ImageKind.Png, 2184, 2972), ImageHeader.TryRead(header));
    }

    [Fact]
    public void Every_frame_style_is_registered_in_the_order_it_is_offered()
    {
        var services = new ServiceCollection().AddPlaytest(_folder.Path);

        Assert.Equal(
            [typeof(StandardFrame), typeof(BorderlessFrame), typeof(LandFrame), typeof(PlaneswalkerFrame), typeof(SagaFrame), typeof(TokenFrame)],
            services.Where(s => s.ServiceType == typeof(IFrameStyle)).Select(s => s.ImplementationType).Take(6));
        Assert.Equal(AlternateFrames.All, services.Where(s => s.ServiceType == typeof(IFrameStyle)).Skip(6).Select(s => s.ImplementationInstance));
        Assert.Contains(services, s => s.ServiceType == typeof(ICustomCardRenderer));
        Assert.Contains(services, s => s.ServiceType == typeof(ICustomCardStore));
    }
}

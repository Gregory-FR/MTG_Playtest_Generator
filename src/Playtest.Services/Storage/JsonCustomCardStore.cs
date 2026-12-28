using Playtest.Core.Creator;
using Playtest.Core.Projects;

namespace Playtest.Services.Storage;

/// <summary>One JSON file per card made in the app. Files are named by ID, so any card name is safe.</summary>
public sealed class JsonCustomCardStore(string folder) : ICustomCardStore
{
    private readonly string _cards = Path.Combine(folder, "Cards");

    public async Task<IReadOnlyList<CustomCardSummary>> ListAsync(CancellationToken cancel = default)
    {
        if (!Directory.Exists(_cards))
            return [];

        var found = new List<CustomCardSummary>();
        foreach (var path in Directory.EnumerateFiles(_cards, "*.json"))
        {
            if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out var id))
                continue;
            var savedAt = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            try
            {
                var card = await ReadAsync(id, cancel);
                found.Add(new CustomCardSummary(id, card.DisplayName, card.Front.TypeLine, savedAt));
            }
            catch (SavedFileException e)
            {
                found.Add(new CustomCardSummary(id, Path.GetFileName(path), "", savedAt, e.Message));
            }
        }
        return found.OrderByDescending(c => c.SavedAt).ToArray();
    }

    public Task<CustomCard> LoadAsync(Guid id, CancellationToken cancel = default) => ReadAsync(id, cancel);

    public Task SaveAsync(CustomCard card, CancellationToken cancel = default) =>
        VersionedJson.WriteAsync(PathFor(card.Id), card, cancel);

    public Task DeleteAsync(Guid id, CancellationToken cancel = default)
    {
        if (File.Exists(PathFor(id)))
            File.Delete(PathFor(id));
        return Task.CompletedTask;
    }

    private string PathFor(Guid id) => Path.Combine(_cards, $"{id:D}.json");

    private async Task<CustomCard> ReadAsync(Guid id, CancellationToken cancel) =>
        // A file that was copied and renamed by hand is a separate card, so its name decides which one it is.
        await VersionedJson.ReadAsync<CustomCard>(PathFor(id), cancel) with { Id = id };
}

using Playtest.Core.Settings;

namespace Playtest.Services.Storage;

public sealed class JsonSettingsStore(string folder) : ISettingsStore
{
    private readonly string _path = Path.Combine(folder, "settings.json");

    public async Task<AppSettings> LoadAsync(CancellationToken cancel = default) =>
        File.Exists(_path) ? await VersionedJson.ReadAsync<AppSettings>(_path, cancel) : new AppSettings();

    public Task SaveAsync(AppSettings settings, CancellationToken cancel = default) =>
        VersionedJson.WriteAsync(_path, settings, cancel);
}

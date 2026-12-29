using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Rendering;
using Playtest.Services.Images;
using Playtest.Services.Storage;

namespace Playtest.Services.Registration;

/// <summary>Everything the app needs, in one place, so the desktop app and the preview stay the same.</summary>
public static partial class PlaytestServices
{
    public static IServiceCollection AddPlaytest(this IServiceCollection services, string dataFolder)
    {
        services.AddSingleton<IProjectStore>(new JsonProjectStore(dataFolder));
        services.AddSingleton<ISettingsStore>(new JsonSettingsStore(dataFolder));
        services.AddSingleton<IImageSanitizer>(new WorkerImageSanitizer());
        services.AddSingleton<IImageLibrary>(s =>
            new FileImageLibrary(Path.Combine(dataFolder, "Library"), s.GetRequiredService<IImageSanitizer>()));
        services.AddKeyedSingleton("Scryfall", (s, _) => new FetchedImages(Path.Combine(dataFolder, "Cards", "fetched.txt"), s.GetRequiredService<IImageLibrary>(), atOnce: 6));
        services.AddKeyedSingleton("Drives", (s, _) => new FetchedImages(Path.Combine(dataFolder, "Drives", "fetched.txt"), s.GetRequiredService<IImageLibrary>(), atOnce: 4));
        services.AddSingleton<IDownloadedImages>(s => new DownloadedImages(
            [s.GetRequiredKeyedService<FetchedImages>("Scryfall"), s.GetRequiredKeyedService<FetchedImages>("Drives")], Path.Combine(dataFolder, "Library")));
        services.AddSingleton<ICardRenderer, CardRenderer>();

        AddSheets(services, dataFolder);
        AddDriveArt(services, dataFolder);
        AddCardCreator(services, dataFolder);
        AddMpcExport(services, dataFolder);
        return services;
    }

    // Each feature fills in its own part, in its own file.
    static partial void AddSheets(IServiceCollection services, string dataFolder);
    static partial void AddDriveArt(IServiceCollection services, string dataFolder);
    static partial void AddCardCreator(IServiceCollection services, string dataFolder);
    static partial void AddMpcExport(IServiceCollection services, string dataFolder);
}

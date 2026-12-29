using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Drives;
using Playtest.Core.Images;
using Playtest.Core.Settings;
using Playtest.Services.Drives;
using Playtest.Services.Images;
using Playtest.Services.Web;

namespace Playtest.Services.Registration;

public static partial class PlaytestServices
{
    static partial void AddDriveArt(IServiceCollection services, string dataFolder)
    {
        var folder = Path.Combine(dataFolder, "Drives");
        services.AddSingleton<IDriveLister>(_ => new PageDriveLister(new AllowedHttp([PageDriveLister.Host])));
        services.AddSingleton(s => new DriveSources(folder, new DriveCrawler(s.GetRequiredService<IDriveLister>())));
        services.AddSingleton<IDriveSources>(s => s.GetRequiredService<DriveSources>());
        services.AddSingleton<IArtFinder>(s => new DriveArtFinder(
            s.GetRequiredService<ISettingsStore>(),
            s.GetRequiredService<DriveSources>(),
            new DriveDownloads(
                new AllowedHttp(DriveDownloads.PreviewHosts),
                new AllowedHttp(DriveDownloads.FileHosts),
                s.GetRequiredService<IImageLibrary>(),
                s.GetRequiredKeyedService<FetchedImages>("Drives"))));
    }
}

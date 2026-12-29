using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Drives;
using Playtest.Core.Export;
using Playtest.Core.Images;
using Playtest.Core.Printing;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Rendering.Cards;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Printing;
using Playtest.Services.Drives;
using Playtest.Services.Export;
using Playtest.Services.Frames;
using Playtest.Services.Images;
using Playtest.Services.Scryfall;
using Playtest.Services.Storage;
using Playtest.Services.Http;

namespace Playtest.Services;

public static class PlaytestServices
{
    /// <summary>Everything the app needs, in one place, so the desktop app and the web app stay the same.</summary>
    public static IServiceCollection AddPlaytest(this IServiceCollection services, string dataFolder)
    {
        string InData(string folder, string file = "") => Path.Combine(dataFolder, folder, file);

        var settings = new JsonSettingsStore(dataFolder);
        var sanitizer = new WorkerImageSanitizer();
        var library = new FileImageLibrary(InData("Library"), sanitizer);
        var fromScryfall = new FetchedImages(InData("Cards", "fetched.txt"), library, atOnce: 6);
        var fromDrives = new FetchedImages(InData("Drives", "fetched.txt"), library, atOnce: 4);
        services.AddSingleton<IProjectStore>(new JsonProjectStore(dataFolder));
        services.AddSingleton<ICustomCardStore>(new JsonCustomCardStore(dataFolder));
        services.AddSingleton<ISettingsStore>(settings);
        services.AddSingleton<IImageSanitizer>(sanitizer);
        services.AddSingleton<IImageLibrary>(library);
        services.AddSingleton<IDownloadedImages>(new DownloadedImages([fromScryfall, fromDrives], InData("Library")));

        var frames = new SetIconPack(new FramePack(new AllowedHttp([FramePack.Host]), sanitizer, dataFolder), new AllowedHttp([SetIconPack.Host]), dataFolder);
        var customCards = new CustomCardRenderer(library, frames);
        services.AddSingleton<ICustomCardRenderer>(customCards);
        services.AddSingleton<ICardRenderer, CardRenderer>();
        services.AddSingleton<ISheetPrinter, SheetPrinter>();
        services.AddSingleton<IMpcExporter, MpcExporter>();

        var scryfall = new ScryfallApi(new AllowedHttp([ScryfallApi.Host]));
        var pictures = new ScryfallPictures(new AllowedHttp([ScryfallArt.ImageHost]), library, fromScryfall);
        var cards = new ScryfallCards(scryfall, InData("Cards", "scryfall.json"));
        var sets = new ScryfallSets(scryfall, frames.Names, InData("Cards", "sets.json"));
        var frameArt = new FrameArt(scryfall, pictures, cards, customCards, library, sets);
        services.AddSingleton<ICardDatabase>(cards);
        services.AddSingleton<ICardNames>(new ScryfallNames(scryfall, InData("Cards", "names.json")));
        services.AddSingleton<ISetSymbols>(sets);
        services.AddSingleton<ICardRemaker>(frameArt);

        var drives = new DriveSources(InData("Drives"), new DriveCrawler(new PageDriveLister(new AllowedHttp([PageDriveLister.Host]))));
        var downloads = new DriveDownloads(new AllowedHttp(DriveDownloads.PreviewHosts), new AllowedHttp(DriveDownloads.FileHosts), library, fromDrives);
        services.AddSingleton<IDriveSources>(drives);

        services.AddSingleton<IArtFinder>(new ScryfallArt(scryfall, pictures, library));
        services.AddSingleton<IArtFinder>(new DriveArtFinder(settings, drives, downloads));
        services.AddSingleton<IArtFinder>(frameArt);
        return services;
    }
}

using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Images;
using Playtest.Core.Printing;
using Playtest.Rendering;
using Playtest.Services.Drives;
using Playtest.Services.Scryfall;
using Playtest.Services.Web;

namespace Playtest.Services.Registration;

public static partial class PlaytestServices
{
    static partial void AddSheets(IServiceCollection services, string dataFolder)
    {
        services.AddSingleton(_ => new ScryfallApi(new AllowedHttp([ScryfallApi.Host])));
        services.AddSingleton<ICardDatabase>(s =>
            new ScryfallCards(s.GetRequiredService<ScryfallApi>(), Path.Combine(dataFolder, "Cards", "scryfall.json")));
        services.AddSingleton<ICardNames>(s =>
            new ScryfallNames(s.GetRequiredService<ScryfallApi>(), Path.Combine(dataFolder, "Cards", "names.json")));
        services.AddSingleton(s => new ScryfallPictures(new AllowedHttp([ScryfallArt.ImageHost]), s.GetRequiredService<IImageLibrary>(),
            new FetchedImages(Path.Combine(dataFolder, "Cards", "fetched.txt"))));
        services.AddSingleton<IArtFinder>(s => new ScryfallArt(
            s.GetRequiredService<ScryfallApi>(), s.GetRequiredService<ScryfallPictures>(), s.GetRequiredService<IImageLibrary>()));
        services.AddSingleton<ISheetPrinter, SheetPrinter>();
    }
}

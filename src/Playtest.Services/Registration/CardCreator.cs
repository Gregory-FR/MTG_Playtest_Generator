using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Creator.Frames;
using Playtest.Rendering.Creator.Real;
using Playtest.Services.Frames;
using Playtest.Services.Scryfall;
using Playtest.Services.Storage;
using Playtest.Services.Web;

namespace Playtest.Services.Registration;

public static partial class PlaytestServices
{
    static partial void AddCardCreator(IServiceCollection services, string dataFolder)
    {
        services.AddSingleton<ICustomCardStore>(new JsonCustomCardStore(dataFolder));

        // Offered in this order. Another set of frames can be added here without changing anything else.
        services.AddSingleton<IFrameStyle, StandardFrame>();
        services.AddSingleton<IFrameStyle, BorderlessFrame>();
        services.AddSingleton<IFrameStyle, LandFrame>();
        services.AddSingleton<IFrameStyle, PlaneswalkerFrame>();
        services.AddSingleton<IFrameStyle, SagaFrame>();
        services.AddSingleton<IFrameStyle, TokenFrame>();
        foreach (var style in AlternateFrames.All)
            services.AddSingleton(style);
        services.AddSingleton<IFramePack>(s => new SetIconPack(
            new FramePack(new AllowedHttp([FramePack.Host]), s.GetRequiredService<IImageSanitizer>(), dataFolder), new AllowedHttp([SetIconPack.Host]), dataFolder));
        services.AddSingleton(s => new ScryfallSets(s.GetRequiredService<ScryfallApi>(), s.GetRequiredService<IFramePack>().Names, Path.Combine(dataFolder, "Cards", "sets.json")));
        services.AddSingleton<ISetSymbols>(s => s.GetRequiredService<ScryfallSets>());
        services.AddSingleton<FrameParts>();
        services.AddSingleton(s => new FrameStyles([.. s.GetServices<IFrameStyle>(), .. RealFrames.All(s.GetRequiredService<FrameParts>())]));
        services.AddSingleton<ICustomCardRenderer, CustomCardRenderer>();
        services.AddSingleton(s => new FrameArt(
            s.GetRequiredService<ScryfallApi>(), s.GetRequiredService<ScryfallPictures>(), s.GetRequiredService<ICardDatabase>(),
            s.GetRequiredService<ICustomCardRenderer>(), s.GetRequiredService<IImageLibrary>(), s.GetRequiredService<ScryfallSets>()));
        services.AddSingleton<IArtFinder>(s => s.GetRequiredService<FrameArt>());
        services.AddSingleton<ICardRemaker>(s => s.GetRequiredService<FrameArt>());
    }
}

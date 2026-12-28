using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Creator;
using Playtest.Rendering.Creator;
using Playtest.Rendering.Creator.Frames;
using Playtest.Services.Storage;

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
        services.AddSingleton<FrameStyles>();
        services.AddSingleton<ICustomCardRenderer, CustomCardRenderer>();
    }
}

using Microsoft.Extensions.DependencyInjection;
using Playtest.UI.Features;

namespace Playtest.UI;

public static class UiServices
{
    public static IServiceCollection AddPlaytestUi(this IServiceCollection services) =>
        services.AddScoped<Workspace>().AddScoped<CardPictures>().AddScoped<ArtPreviews>().AddScoped<FullSizePull>().AddScoped<AutoArt>().AddScoped<ArtCleanup>();
}

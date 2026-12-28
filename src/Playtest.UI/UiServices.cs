using Microsoft.Extensions.DependencyInjection;

namespace Playtest.UI;

public static class UiServices
{
    public static IServiceCollection AddPlaytestUi(this IServiceCollection services) =>
        services.AddScoped<Workspace>().AddScoped<CardPictures>();
}

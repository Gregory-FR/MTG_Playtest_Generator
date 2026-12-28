using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Export;
using Playtest.Services.Export;

namespace Playtest.Services.Registration;

public static partial class PlaytestServices
{
    static partial void AddMpcExport(IServiceCollection services, string dataFolder) =>
        services.AddSingleton<IMpcExporter, MpcExporter>();
}

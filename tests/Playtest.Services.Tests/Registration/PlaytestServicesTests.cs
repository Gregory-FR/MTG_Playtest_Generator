using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Projects;
using Playtest.Core.Storage;
using Playtest.Services.Registration;

namespace Playtest.Services.Tests.Registration;

public sealed class PlaytestServicesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly ServiceCollection _services = [];

    public PlaytestServicesTests() => _services.AddPlaytest(_folder.Path);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Every_registered_service_can_be_built()
    {
        using var provider = _services.BuildServiceProvider();
        foreach (var service in _services)
        {
            Assert.All(
                service.IsKeyedService ? provider.GetKeyedServices(service.ServiceType, service.ServiceKey) : provider.GetServices(service.ServiceType),
                Assert.NotNull);
        }
    }

    [Fact]
    public void Everything_Core_asks_for_is_registered_but_for_what_the_window_supplies()
    {
        var asked = typeof(Project).Assembly.GetExportedTypes().Where(t => t.IsInterface);
        Assert.Equal([typeof(IFileSaver), typeof(IFolderPicker)], asked.Except(_services.Select(s => s.ServiceType)).OrderBy(t => t.Name));
    }
}

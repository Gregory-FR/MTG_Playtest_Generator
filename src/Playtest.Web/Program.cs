using Playtest.Core.Storage;
using Playtest.Services;
using Playtest.UI;
using Playtest.Web.Components;
using Playtest.Web.Services;

// Shows the app in a browser on this computer. It has no sign-in, so it must never listen on anything but localhost.

var source = Path.GetFullPath("../..");
var isDownload = !File.Exists(Path.Combine(source, "PlaytestGenerator.slnx"));

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = isDownload ? AppContext.BaseDirectory : Directory.GetCurrentDirectory(),
});
var port = builder.Configuration.GetValue("port", 5199);
var address = $"http://localhost:{port}";
if (isDownload)
{
    if (await Browser.HasAppAsync(address))
    {
        Browser.Open(address);
        return;
    }
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
}
builder.WebHost.UseStaticWebAssets();
builder.WebHost.ConfigureKestrel(k => k.ListenLocalhost(port));

var data = builder.Configuration["data"] ?? (isDownload
    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MTG Playtest Generator")
    : Path.Combine(source, "data"));
var exports = Path.GetFullPath(Path.Combine(data, "Exports"));
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 1024 * 1024); // a long decklist arrives in one piece
builder.Services.AddPlaytest(data);
builder.Services.AddPlaytestUi();
builder.Services.AddSingleton<IFolderPicker>(new ExportsFolderPicker(exports));
builder.Services.AddSingleton<IFileSaver>(new ExportsFolderSaver(exports));

var app = builder.Build();
app.Use((context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'; base-uri 'self'";
    return next();
});
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddAdditionalAssemblies(typeof(Routes).Assembly).AddInteractiveServerRenderMode();
if (isDownload)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        Console.WriteLine($"MTG Playtest Generator is open in your browser at {address}");
        Console.WriteLine("Keep this window open while you use it. Close it to stop the app.");
        Browser.Open(address);
    });
}
app.Run();

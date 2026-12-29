using Playtest.Core.Storage;
using Playtest.Preview;
using Playtest.Services.Registration;
using Playtest.UI;

// Shows the app's screens in a browser on this computer, for development only.
// It has no sign-in, so it must never listen on anything but localhost.

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.WebHost.ConfigureKestrel(k => k.ListenLocalhost(builder.Configuration.GetValue("port", 5199)));

var data = builder.Configuration["data"] ?? Path.Combine(builder.Environment.ContentRootPath, "../../data");
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 1024 * 1024); // a long decklist arrives in one piece
builder.Services.AddPlaytest(data);
builder.Services.AddPlaytestUi();
builder.Services.AddSingleton<Playtest.Core.Storage.IFolderPicker>(new PreviewFolderPicker(data));
builder.Services.AddSingleton<IFileSaver>(new ExportsFolderSaver(Path.Combine(data, "Exports")));

var app = builder.Build();
app.Use((context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'; base-uri 'self'";
    return next();
});
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<Page>().AddInteractiveServerRenderMode();
app.Run();

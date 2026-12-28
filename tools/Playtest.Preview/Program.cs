using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.Preview;
using Playtest.Services.Storage;
using Playtest.UI;

// Shows the app's screens in a browser on this computer, for development only.
// It has no sign-in, so it must never listen on anything but localhost.

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.WebHost.ConfigureKestrel(k => k.ListenLocalhost(5199));

var data = builder.Configuration["data"] ?? Path.Combine(builder.Environment.ContentRootPath, "../../data");
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<IProjectStore>(new JsonProjectStore(data));
builder.Services.AddSingleton<ISettingsStore>(new JsonSettingsStore(data));
builder.Services.AddScoped<Workspace>();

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

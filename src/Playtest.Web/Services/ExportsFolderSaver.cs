using Playtest.Core.Storage;
using Playtest.Services.Storage;

namespace Playtest.Web.Services;

/// <summary>A browser page can't open a save window, so files go to one folder, and the page links to them.</summary>
internal sealed class ExportsFolderSaver(string folder) : IFileSaver
{
    private const string Address = "/exports/";

    public async Task<SavedCopy?> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default)
    {
        var name = Path.GetFileName(suggestedName);
        var path = Path.Combine(folder, name);
        await WholeFile.WriteAsync(path, write, cancel);
        return new SavedCopy(path, Address + Uri.EscapeDataString(name));
    }

    /// <summary>Only PDFs directly in the folder. Goes before the page's content security policy, which would stop the browser's PDF viewer.</summary>
    public static void Serve(WebApplication app, string folder) => app.Use(async (context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments(Address.TrimEnd('/'), out var rest))
        {
            await next();
            return;
        }
        var name = rest.Value?.TrimStart('/') ?? "";
        var path = Path.Combine(folder, Path.GetFileName(name));
        var isOurs = HttpMethods.IsGet(context.Request.Method) && name == Path.GetFileName(name) && name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(path);
        context.Response.Headers.CacheControl = "no-store"; // the next one saved often has the same name
        context.Response.Headers.XContentTypeOptions = "nosniff";
        await (isOurs ? Results.File(path, "application/pdf") : Results.NotFound()).ExecuteAsync(context);
    });
}

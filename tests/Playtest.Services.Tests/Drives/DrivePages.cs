using System.Net;
using System.Text;

namespace Playtest.Services.Tests.Drives;

/// <summary>Made-up folder pages in the shape Google uses. All names are invented.</summary>
internal static class DrivePages
{
    public static string Folder(string id, string name) =>
        Entry(id, name, $"https://drive.google.com/drive/folders/{id}", """<div aria-label="Folder" class="icon-color-1"></div>""");

    public static string File(string id, string name, bool hasPreview = true) =>
        Entry(id, name, $"https://drive.google.com/file/d/{id}/view?usp=drive_web",
            (hasPreview ? $"""<img src="{Preview(id)}" alt="PNG Image"/>""" : "") + Icon);

    public static string Document(string id, string name) =>
        Entry(id, name, $"https://docs.google.com/document/d/{id}/edit?usp=drive_web", $"""<img src="{Preview(id)}" alt="Document"/>""" + Icon);

    public static string Preview(string id, int size = 190) => $"https://lh3.googleusercontent.com/drive-storage/{id}=s{size}";

    public static string Page(string name, params string[] entries) =>
        $"""<!DOCTYPE html><html><head><title>{WebUtility.HtmlEncode(name)}</title></head><body><div class="flip-contents"><div class="flip-entries">{string.Concat(entries)}</div></div></body></html>""";

    public static HttpResponseMessage Html(string html, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(html, Encoding.UTF8, "text/html") };

    public static HttpResponseMessage RedirectTo(string address) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(address) } };

    private const string Icon = """<img src="https://drive-thirdparty.googleusercontent.com/16/type/image/png" alt=""/>""";

    private static string Entry(string id, string name, string link, string picture) =>
        $"""<div class="flip-entry" id="entry-{id}" tabindex="0" role="link"><div class="flip-entry-info"><a href="{link}" target="_blank"><div class="flip-entry-visual">{picture}</div><div class="flip-entry-title">{WebUtility.HtmlEncode(name)}</div></a></div><div class="flip-entry-last-modified"><div>1/2/20</div></div></div>""";
}

using System.Text.Json;
using System.Text.Json.Serialization;
using Playtest.Core.Projects;

namespace Playtest.Services.Storage;

/// <summary>Reads and writes our JSON files, each stamped with the format version that made it.</summary>
internal static class VersionedJson
{
    public const int CurrentVersion = 1;

    private sealed record Envelope<T>(int Version, T Content);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static Task WriteAsync<T>(string path, T content, CancellationToken cancel) =>
        WholeFile.WriteAsync(path, JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(CurrentVersion, content), Options), cancel);

    /// <summary>For answers that are only remembered. Without the file, or with a damaged one, they are just asked for again.</summary>
    public static async Task<T?> RecallAsync<T>(string path, CancellationToken cancel) where T : class
    {
        try { return File.Exists(path) ? await ReadAsync<T>(path, cancel) : null; }
        catch (SavedFileException) { return null; }
    }

    /// <summary>The other half of <see cref="RecallAsync"/>. If it can't be written, the answers are still good for now.</summary>
    public static async Task RememberAsync<T>(string path, T content, CancellationToken cancel) where T : class
    {
        try { await WriteAsync(path, content, cancel); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static async Task<T> ReadAsync<T>(string path, CancellationToken cancel)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cancel);

            // Check the version first: a newer file may not fit today's shape at all.
            using (var document = JsonDocument.Parse(bytes))
            {
                if (document.RootElement.GetProperty("version").GetInt32() > CurrentVersion)
                    throw new SavedFileException("This was saved by a newer version of the app. Update the app to open it.");
            }
            var envelope = JsonSerializer.Deserialize<Envelope<T>>(bytes, Options);
            return envelope is { Content: { } content } ? content : throw new JsonException("The file is empty.");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new SavedFileException("This file is damaged and can't be read.", e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SavedFileException("This file can't be found or opened.", e);
        }
    }
}

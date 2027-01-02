namespace Playtest.Core.Storage;

/// <param name="Link">Opens it in a browser, if the app is running in one.</param>
public sealed record SavedCopy(string Path, string? Link = null);

public interface IFileSaver
{
    /// <summary>If writing fails or is cancelled, nothing is left behind and an older file with that name is untouched.</summary>
    /// <returns>Null if the person changed their mind.</returns>
    Task<SavedCopy?> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default);
}

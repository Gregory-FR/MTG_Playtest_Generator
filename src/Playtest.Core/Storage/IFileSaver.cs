namespace Playtest.Core.Storage;

/// <summary>Lets the person choose where a file goes, then saves it there.</summary>
public interface IFileSaver
{
    /// <summary>
    /// A file appears only once <paramref name="write"/> has finished. If it fails or is
    /// cancelled, nothing is left behind and any older file with that name is untouched.
    /// </summary>
    /// <returns>False if the person changed their mind about saving.</returns>
    Task<bool> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default);
}

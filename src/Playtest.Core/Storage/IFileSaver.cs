namespace Playtest.Core.Storage;

public interface IFileSaver
{
    /// <summary>If writing fails or is cancelled, nothing is left behind and an older file with that name is untouched.</summary>
    /// <returns>False if the person changed their mind.</returns>
    Task<bool> SaveAsync(string suggestedName, Func<Stream, CancellationToken, Task> write, CancellationToken cancel = default);
}

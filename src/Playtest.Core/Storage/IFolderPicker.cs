namespace Playtest.Core.Storage;

public interface IFolderPicker
{
    /// <summary>The full path, or null if the person changed their mind.</summary>
    Task<string?> PickAsync(string title, CancellationToken cancel = default);
}

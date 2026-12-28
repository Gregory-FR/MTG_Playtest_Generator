namespace Playtest.Core.Storage;

/// <summary>Asks the person which folder to use. Each host shows its own window for this.</summary>
public interface IFolderPicker
{
    /// <summary>The full path chosen, or null if the person changed their mind.</summary>
    Task<string?> PickAsync(string title, CancellationToken cancel = default);
}

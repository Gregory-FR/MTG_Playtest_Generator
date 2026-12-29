namespace Playtest.Rendering.Creator.Real;

/// <summary>Real card frames, fonts and mana symbols, which the app downloads instead of containing.</summary>
public interface IFramePack
{
    /// <summary>Every file the pack can supply.</summary>
    IReadOnlySet<string> Names { get; }

    /// <summary>Makes sure these are on this PC and have passed their checks.</summary>
    Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default);

    /// <summary>A file fetched before.</summary>
    byte[] Read(string name);
}

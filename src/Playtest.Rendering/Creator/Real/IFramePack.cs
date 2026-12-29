namespace Playtest.Rendering.Creator.Real;

/// <summary>Real card frames, fonts and mana symbols, which the app downloads instead of containing.</summary>
public interface IFramePack
{
    /// <summary>Every file the pack can supply.</summary>
    IReadOnlySet<string> Names { get; }

    /// <summary>Makes sure these are on this PC and have passed their checks.</summary>
    Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default);

    /// <summary>The file with a set's plain black symbol, for sets that have no coloured ones. Null if the pack has no such thing.
    /// It may turn out not to exist when it is fetched. That is no error, but reading it then is.</summary>
    string? IconFor(string set) => null;

    /// <summary>A file fetched before.</summary>
    /// <exception cref="IOException">There was no such icon, or it hasn't been fetched.</exception>
    byte[] Read(string name);
}

namespace Playtest.Rendering.Creator.Real;

/// <summary>Real frames, fonts and mana symbols, which the app downloads instead of containing.</summary>
public interface IFramePack
{
    IReadOnlySet<string> Names { get; }

    /// <summary>Makes sure these are on this PC and have passed their checks.</summary>
    Task FetchAsync(IReadOnlyCollection<string> names, CancellationToken cancel = default);

    /// <summary>A set's plain black symbol, for sets without coloured ones, or null. It may turn out not to exist when fetched: that is no error, but reading it is.</summary>
    string? IconFor(string set) => null;

    /// <exception cref="IOException">There was no such icon, or it hasn't been fetched.</exception>
    byte[] Read(string name);
}

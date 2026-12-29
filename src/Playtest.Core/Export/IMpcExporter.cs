using Playtest.Core.Projects;

namespace Playtest.Core.Export;

public enum MpcProblemKind { NoArt, PreviewOnly, PictureMissing }

/// <param name="Name">The card's name, or "Card back".</param>
/// <param name="Count">How many physical cards it affects.</param>
public sealed record MpcProblem(string Name, int Count, MpcProblemKind Kind)
{
    public string Describe() => Kind switch
    {
        MpcProblemKind.NoArt => "no art chosen, so only its name will be printed",
        MpcProblemKind.PreviewOnly => "only a small preview picture, so it may print blurry",
        _ => "its picture can't be found on this computer, so only its name will be printed",
    };
}

/// <param name="ParentFolder">New folders go inside it. Nothing already there is changed.</param>
/// <param name="SplitLargeOrder">Allows more cards than one order can hold, as numbered parts.</param>
public sealed record MpcExportRequest(
    Project Project, string ParentFolder, int Dpi = MpcOrder.DefaultDpi, bool SplitLargeOrder = false);

public readonly record struct MpcProgress(int Done, int Total);

/// <summary>Ready to upload as one order.</summary>
public sealed record MpcFolder(string Path, int CardCount);

/// <summary>Nothing is left behind. The message is shown to the person.</summary>
public sealed class MpcExportException(string message, Exception? inner = null) : Exception(message, inner);

public interface IMpcExporter
{
    IReadOnlyList<MpcProblem> Check(Project project);

    /// <exception cref="MpcExportException">The files couldn't be made.</exception>
    Task<IReadOnlyList<MpcFolder>> ExportAsync(
        MpcExportRequest request, IProgress<MpcProgress>? progress = null, CancellationToken cancel = default);
}

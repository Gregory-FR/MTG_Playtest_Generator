using System.Collections.Immutable;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Core.Settings;

public enum ArtSourceKind { FinishedCards, ArtOnly }

public sealed record ArtSource(string DriveFolderId, string Name, ArtSourceKind Kind);

public sealed record AppSettings
{
    /// <summary>In the order their art is listed.</summary>
    public ImmutableList<ArtSource> Sources { get; init; } = [];

    /// <summary>Newest first.</summary>
    public ImmutableList<ArtRef> UploadedBacks { get; init; } = [];

    public bool IsDark { get; init; }

    public ArtRef DefaultBack { get; init; } = CardBacks.Magic;

    /// <summary>If false, whatever back they have came from the app.</summary>
    public bool IsBackChosen { get; init; }

    public PaperSize DefaultPaper { get; init; } = PaperSize.Letter;
    public CutterProfile DefaultCutter { get; init; } = CutterProfile.Default;

    public Project NewProject() =>
        WithNewBack(Project.Create() with { Back = DefaultBack, Paper = DefaultPaper, Cutter = DefaultCutter });

    /// <summary>Everything once started with the plain back. It makes way for the Magic one unless it may have been chosen.</summary>
    public Project WithNewBack(Project project) =>
        !IsBackChosen && ArtRef.PlainBack.IsSameArt(project.Back) ? project with { Back = CardBacks.Magic } : project;
}

public interface ISettingsStore
{
    /// <exception cref="SavedFileException">The settings file is damaged. It is left untouched.</exception>
    Task<AppSettings> LoadAsync(CancellationToken cancel = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancel = default);
}

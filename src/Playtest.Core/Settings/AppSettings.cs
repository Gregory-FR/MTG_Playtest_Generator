using System.Collections.Immutable;
using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Core.Settings;

public enum ArtSourceKind { FinishedCards, ArtOnly }

/// <summary>A public Google Drive folder the person added.</summary>
public sealed record ArtSource(string DriveFolderId, string Name, ArtSourceKind Kind);

/// <summary>Settings for the whole app, shared by every project.</summary>
public sealed record AppSettings
{
    /// <summary>In the order their art is listed. A source stays until it is removed.</summary>
    public ImmutableList<ArtSource> Sources { get; init; } = [];

    /// <summary>Card backs the person has uploaded, newest first, so they can be used again.</summary>
    public ImmutableList<ArtRef> UploadedBacks { get; init; } = [];

    public bool IsDark { get; init; }

    // What a new project starts with.
    public ArtRef DefaultBack { get; init; } = CardBacks.Magic;

    /// <summary>False if the person never chose a back, so whatever they have came from the app.</summary>
    public bool IsBackChosen { get; init; }

    public PaperSize DefaultPaper { get; init; } = PaperSize.Letter;
    public CutterProfile DefaultCutter { get; init; } = CutterProfile.Default;

    public Project NewProject() =>
        WithNewBack(Project.Create() with { Back = DefaultBack, Paper = DefaultPaper, Cutter = DefaultCutter });

    /// <summary>The plain back was what everything used to start with. It makes way for the Magic one unless it may have been chosen.</summary>
    public Project WithNewBack(Project project) =>
        !IsBackChosen && ArtRef.PlainBack.IsSameArt(project.Back) ? project with { Back = CardBacks.Magic } : project;
}

public interface ISettingsStore
{
    /// <exception cref="SavedFileException">The settings file is damaged. It is left untouched.</exception>
    Task<AppSettings> LoadAsync(CancellationToken cancel = default);

    Task SaveAsync(AppSettings settings, CancellationToken cancel = default);
}

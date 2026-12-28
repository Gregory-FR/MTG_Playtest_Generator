using Playtest.Core.Layout;
using Playtest.Core.Projects;

namespace Playtest.Core.Images;

/// <summary>Draws finished card images. The screen, the print PDF and the MPC files all use this, so they match.</summary>
public interface ICardRenderer
{
    /// <summary>A PNG of one card face with bleed on all sides, exactly the size asked for.</summary>
    /// <param name="name">Shown on a placeholder when there is no art.</param>
    Task<byte[]> RenderAsync(ArtRef? art, string name, CardFormat card, double bleedMm, double dpi, CancellationToken cancel = default);
}

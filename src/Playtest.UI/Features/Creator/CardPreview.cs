using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;

namespace Playtest.UI.Features.Creator;

/// <summary>
/// Redraws the preview as a card changes. It waits a moment for typing to settle and draws one
/// at a time, always the newest, so an old picture can never replace a newer one.
/// </summary>
internal sealed class CardPreview(ICustomCardRenderer renderer, Action<DrawnCard?> show)
{
    public const double Dpi = 220;
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(60);

    private CustomFace? _next;
    private bool _isDrawing;
    private int _subject;

    /// <summary>Forgets drawings under way, because the window now shows a different face.</summary>
    public void Restart() => _subject++;

    public async Task DrawAsync(CustomFace face)
    {
        _next = face;
        if (_isDrawing) return;
        _isDrawing = true;
        try
        {
            while (_next is not null)
            {
                await Task.Delay(Settle);
                var (now, subject) = (_next, _subject);
                _next = null;
                DrawnCard? drawn = null;
                try
                {
                    drawn = await renderer.DrawAsync(now, Dpi);
                }
                catch (Exception e) when (e is OutsideServiceException or ImageRejectedException or IOException or InvalidDataException or UnauthorizedAccessException) { }
                if (subject == _subject)
                    show(drawn);
            }
        }
        finally
        {
            _isDrawing = false;
        }
    }
}

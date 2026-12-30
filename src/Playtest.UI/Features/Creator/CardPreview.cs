using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;

namespace Playtest.UI.Features.Creator;

/// <summary>Draws one at a time, always the newest, so an old picture never replaces a newer one.</summary>
internal sealed class CardPreview(ICustomCardRenderer renderer, Action<DrawnCard?> show)
{
    public const double Dpi = 220;
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(60), Rest = TimeSpan.FromMilliseconds(300);

    private CustomFace? _next;
    private CancellationTokenSource? _finishing;
    private bool _isDrawing;
    private int _subject;

    // Drops drawings under way, as the window now shows a different face.
    public void Restart()
    {
        _subject++;
        _finishing?.Cancel();
    }

    public async Task DrawAsync(CustomFace face)
    {
        _next = face;
        _finishing?.Cancel();
        if (_isDrawing) return;
        _isDrawing = true;
        try
        {
            while (_next is not null)
            {
                await Task.Delay(Settle);
                var (now, subject) = (_next, _subject);
                _next = null;
                // Filling gaps well takes a second or two, so that waits until the art lies still.
                var drawn = await TryAsync(now, isQuick: now.Crop.FillsGaps, default);
                if (subject == _subject)
                    show(drawn);
                if (!now.Crop.FillsGaps || drawn is null || _next is not null || subject != _subject) continue;

                using var stop = _finishing = new CancellationTokenSource();
                try
                {
                    await Task.Delay(Rest, stop.Token);
                    drawn = await TryAsync(now, isQuick: false, stop.Token);
                    if (subject == _subject && !stop.IsCancellationRequested)
                        show(drawn);
                }
                catch (OperationCanceledException) { } // moved again
                finally
                {
                    _finishing = null;
                }
            }
        }
        finally
        {
            _isDrawing = false;
        }
    }

    private async Task<DrawnCard?> TryAsync(CustomFace face, bool isQuick, CancellationToken cancel)
    {
        try
        {
            return await renderer.DrawAsync(face, Dpi, cancel, isQuick);
        }
        catch (Exception e) when (e is OutsideServiceException or ImageRejectedException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

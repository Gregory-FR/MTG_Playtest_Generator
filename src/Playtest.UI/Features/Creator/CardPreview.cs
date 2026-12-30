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

    // Only change with the text and the frame, so moving the art leaves them alone.
    private (CustomFace For, byte[]? Frame, byte[]? Words, FramePart SeeThrough)? _over;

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
                var drawn = await TryAsync(now, isQuick: true, default);
                if (subject == _subject)
                    show(drawn);
                if (drawn is not { IsRough: true } || _next is not null || subject != _subject) continue;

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
            var over = face with { ArtKey = null, ArtName = null, Crop = ArtCrop.Default, InFront = null };
            var isArtOnly = _over is { } had && had.For == over;
            var drawn = await renderer.DrawLayersAsync(face, Dpi, isArtOnly, isQuick, cancel);
            if (!isArtOnly) _over = (over, drawn.Frame, drawn.Words, drawn.SeeThrough);
            return drawn with { Frame = _over?.Frame, Words = _over?.Words, SeeThrough = _over?.SeeThrough ?? FramePart.None };
        }
        catch (Exception e) when (e is OutsideServiceException or ImageRejectedException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

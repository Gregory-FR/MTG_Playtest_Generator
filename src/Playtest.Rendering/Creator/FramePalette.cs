using Playtest.Core.Creator;
using SkiaSharp;

namespace Playtest.Rendering.Creator;

/// <param name="Ground">The frame itself.</param>
/// <param name="Deep">A darker shade of it, for depth and outlines.</param>
/// <param name="Panel">Behind dark text.</param>
/// <param name="GroundInk">Small text straight on the frame.</param>
internal sealed record FramePalette(SKColor Ground, SKColor Deep, SKColor Panel, SKColor GroundInk)
{
    /// <summary>Behind the type line, a shade darker than the panel.</summary>
    public SKColor Lid { get; init; } = Pen.Mix(Panel, Ground, .2);

    /// <summary>The right-hand side of a two-colour frame.</summary>
    public (SKColor Ground, SKColor Deep)? Second { get; init; }

    private static readonly SKColor Light = new(0xFF, 0xFF, 0xFF, 0xE8);

    public static FramePalette For(CustomFace face)
    {
        var theme = CardColours.For(face);
        var palette = For(theme);
        if (theme != CardColour.Gold || ManaText.ColoursIn(face.ManaCost) is not { Length: 2 } pair)
            return palette;

        // Two colours show both, with gold boxes between them.
        var (left, right) = (For(CardColours.FromLetters(pair[..1])), For(CardColours.FromLetters(pair[1..])));
        var ink = left.GroundInk; // the small print starts on the left
        return palette with { Ground = left.Ground, Deep = left.Deep, GroundInk = ink, Second = (right.Ground, right.Deep) };
    }

    public static FramePalette For(CardColour colour) => colour switch
    {
        CardColour.White => new(new(0xDD, 0xD2, 0xB0), new(0x7C, 0x6B, 0x40), new(0xFC, 0xFA, 0xF2), new(0x1E, 0x19, 0x0A)),
        CardColour.Blue => new(new(0x2B, 0x6D, 0xA8), new(0x12, 0x38, 0x60), new(0xE8, 0xF1, 0xF9), Light),
        CardColour.Black => new(new(0x4A, 0x43, 0x52), new(0x1D, 0x19, 0x22), new(0xE6, 0xE2, 0xE8), Light),
        CardColour.Red => new(new(0xB9, 0x4A, 0x32), new(0x6B, 0x1E, 0x14), new(0xFB, 0xEC, 0xE5), Light),
        CardColour.Green => new(new(0x3A, 0x80, 0x55), new(0x16, 0x42, 0x28), new(0xE8, 0xF3, 0xE8), Light),
        CardColour.Gold => new(new(0xC9, 0xA2, 0x45), new(0x82, 0x5F, 0x18), new(0xFB, 0xF4, 0xDE), new(0x2E, 0x22, 0x06)),
        CardColour.Artifact => new(new(0x71, 0x87, 0x98), new(0x38, 0x48, 0x55), new(0xE7, 0xED, 0xF1), Light),
        CardColour.Land => new(new(0x8F, 0x74, 0x5B), new(0x4E, 0x3B, 0x2A), new(0xF4, 0xED, 0xE3), Light),
        _ => new(new(0xAA, 0xB0, 0xB6), new(0x6A, 0x72, 0x7A), new(0xF3, 0xF5, 0xF6), new(0x20, 0x24, 0x28)),
    };
}

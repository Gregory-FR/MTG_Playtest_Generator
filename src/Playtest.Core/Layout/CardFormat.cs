namespace Playtest.Core.Layout;

/// <summary>The finished size of a card after die cutting, in millimetres.</summary>
public sealed record CardFormat(string Name, double WidthMm, double HeightMm, double CornerRadiusMm)
{
    public static CardFormat Standard { get; } = new("Standard card", 63, 88, 3);
}

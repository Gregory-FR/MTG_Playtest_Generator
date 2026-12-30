using System.Text.Json.Serialization;

namespace Playtest.Core.Creator;

public enum StatsKind { PowerToughness, Loyalty, Defense }

/// <summary>The boxes of a frame that can be see-through. All else on it is solid.</summary>
[Flags]
public enum FramePart
{
    None = 0,
    Title = 1,
    RealName = 2,
    TypeLine = 4,
    Text = 8,
    Stats = 16,
}

public sealed record CustomFace
{
    public const int MaxLineLength = 200;
    public const int MaxTextLength = 4000;

    public string Name { get; init; } = "";

    /// <summary>Shown as the title, with the real name smaller below. Null when switched off.</summary>
    public string? Nickname { get; init; }

    public string ManaCost { get; init; } = "";
    public string TypeLine { get; init; } = "";
    public string RulesText { get; init; } = "";
    public string FlavorText { get; init; } = "";
    public string Power { get; init; } = "";
    public string Toughness { get; init; } = "";
    public string Loyalty { get; init; } = "";
    public string Defense { get; init; } = "";
    public string Artist { get; init; } = "";

    /// <summary>A set code and rarity letter, such as khm-m. Only real frames print it.</summary>
    public string SetSymbol { get; init; } = "";

    /// <summary>Null follows the mana cost and type.</summary>
    public CardColour? Colour { get; init; }

    /// <summary>An unknown one is drawn as the standard frame.</summary>
    public string Style { get; init; } = FrameStyleIds.Standard;

    /// <summary>The parts no art shows through, though it would on the real frame.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public FramePart Solid { get; init; }

    /// <summary>In the image library.</summary>
    public string? ArtKey { get; init; }
    public ArtCrop Crop { get; init; } = ArtCrop.Default;

    /// <summary>Which parts of the art come in front of the frame, though never of the text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<BrushStroke>? InFront { get; init; }

    /// <summary>Where the art is from, as shown to the person.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ArtName { get; init; }

    public bool HasNickname => !string.IsNullOrWhiteSpace(Nickname);

    public string Title => (HasNickname ? Nickname! : Name).Trim();

    [JsonIgnore] public bool IsBlank => string.IsNullOrWhiteSpace(RulesText) && string.IsNullOrWhiteSpace(FlavorText);

    public StatsKind StatsKind =>
        Power.Length + Toughness.Length > 0 ? StatsKind.PowerToughness
        : Loyalty.Length > 0 ? StatsKind.Loyalty
        : Defense.Length > 0 ? StatsKind.Defense
        : Is("Planeswalker") || (TypeLine.Length == 0 && Style == FrameStyleIds.Planeswalker) ? StatsKind.Loyalty
        : Is("Battle") ? StatsKind.Defense
        : StatsKind.PowerToughness;

    /// <summary>Such as 3/3.</summary>
    public string Stats => StatsKind switch
    {
        StatsKind.Loyalty => Loyalty,
        StatsKind.Defense => Defense,
        _ => Power.Length + Toughness.Length == 0 ? "" : $"{Power}/{Toughness}",
    };

    /// <param name="type">One word, such as Legendary.</param>
    public bool Is(string type) => TypeLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(type, StringComparer.OrdinalIgnoreCase);

    public CustomFace WithStats(StatsKind kind, string text)
    {
        var parts = text.Split('/', 2, StringSplitOptions.TrimEntries);
        var cleared = this with { Power = "", Toughness = "", Loyalty = "", Defense = "" };
        return kind switch
        {
            StatsKind.Loyalty => cleared with { Loyalty = text.Trim() },
            StatsKind.Defense => cleared with { Defense = text.Trim() },
            _ => cleared with { Power = parts[0], Toughness = parts.ElementAtOrDefault(1) ?? "" },
        };
    }
}

/// <summary>Kept so it can be edited again. Projects hold only its finished picture.</summary>
public sealed record CustomCard(Guid Id, CustomFace Front)
{
    public CustomFace? Back { get; init; }

    public static CustomCard Create() => new(Guid.NewGuid(), new CustomFace());

    public string DisplayName => Front.Title.Length == 0 ? "Unnamed card" : Front.Title;
}

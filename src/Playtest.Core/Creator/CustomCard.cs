using System.Text.Json.Serialization;

namespace Playtest.Core.Creator;

/// <summary>What the bottom corner of a card shows.</summary>
public enum StatsKind { PowerToughness, Loyalty, Defense }

/// <summary>One face of a card made in the app. Values never change in place: each edit returns a new face.</summary>
public sealed record CustomFace
{
    public const int MaxLineLength = 200;
    public const int MaxTextLength = 4000;

    /// <summary>The real card name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Shown as the title when set, with the real name in a smaller box below. Null when switched off.</summary>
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

    /// <summary>The set's code and a rarity letter, such as khm-m. Only real frames print it.</summary>
    public string SetSymbol { get; init; } = "";

    /// <summary>Null follows the mana cost and type.</summary>
    public CardColour? Colour { get; init; }

    /// <summary>The frame style's ID. An unknown one is drawn with the standard frame.</summary>
    public string Style { get; init; } = FrameStyleIds.Standard;

    /// <summary>The art's key in the image library.</summary>
    public string? ArtKey { get; init; }
    public ArtCrop Crop { get; init; } = ArtCrop.Default;

    public bool HasNickname => !string.IsNullOrWhiteSpace(Nickname);

    /// <summary>What the title bar says.</summary>
    public string Title => (HasNickname ? Nickname! : Name).Trim();

    /// <summary>True when there is nothing for a text box to hold.</summary>
    [JsonIgnore] public bool IsBlank => string.IsNullOrWhiteSpace(RulesText) && string.IsNullOrWhiteSpace(FlavorText);

    public StatsKind StatsKind =>
        Power.Length + Toughness.Length > 0 ? StatsKind.PowerToughness
        : Loyalty.Length > 0 ? StatsKind.Loyalty
        : Defense.Length > 0 ? StatsKind.Defense
        : Is("Planeswalker") || (TypeLine.Length == 0 && Style == FrameStyleIds.Planeswalker) ? StatsKind.Loyalty
        : Is("Battle") ? StatsKind.Defense
        : StatsKind.PowerToughness;

    /// <summary>The bottom corner as one piece of text, such as 3/3.</summary>
    public string Stats => StatsKind switch
    {
        StatsKind.Loyalty => Loyalty,
        StatsKind.Defense => Defense,
        _ => Power.Length + Toughness.Length == 0 ? "" : $"{Power}/{Toughness}",
    };

    /// <param name="type">One word of a type line, such as Land or Legendary.</param>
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

/// <summary>A card made in the app, kept so it can be edited again. Projects hold only its finished picture.</summary>
public sealed record CustomCard(Guid Id, CustomFace Front)
{
    public CustomFace? Back { get; init; }

    public static CustomCard Create() => new(Guid.NewGuid(), new CustomFace());

    public string DisplayName => Front.Title.Length == 0 ? "Unnamed card" : Front.Title;
}

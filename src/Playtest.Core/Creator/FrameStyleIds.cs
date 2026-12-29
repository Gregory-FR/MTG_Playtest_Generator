namespace Playtest.Core.Creator;

/// <summary>The IDs of the frame styles the app comes with. They are saved in files, so never change one.</summary>
public static class FrameStyleIds
{
    public const string Standard = "standard";
    public const string Borderless = "borderless";
    public const string Land = "land";
    public const string Planeswalker = "planeswalker";
    public const string Saga = "saga";
    public const string Token = "token";

    public const string NoFullArt = "There's no full-art frame for this kind of card.";

    /// <summary>The style that suits a type line.</summary>
    public static string For(string typeLine)
    {
        var types = typeLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Has("Token") ? Token
            : Has("Planeswalker") ? Planeswalker
            : Has("Saga") ? Saga
            : Has("Land") && !Has("Creature") ? Land
            : Standard;

        bool Has(string type) => types.Contains(type, StringComparer.OrdinalIgnoreCase);
    }
}

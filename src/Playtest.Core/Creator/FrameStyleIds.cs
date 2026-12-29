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

    /// <summary>The style that suits a face's type line.</summary>
    public static string For(CustomFace face) =>
        face.Is("Token") ? Token
        : face.Is("Planeswalker") ? Planeswalker
        : face.Is("Saga") ? Saga
        : face.Is("Land") && !face.Is("Creature") ? Land
        : Standard;
}

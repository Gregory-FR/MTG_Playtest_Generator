namespace Playtest.Core.Creator;

/// <summary>Saved in files, so never change one.</summary>
public static class FrameStyleIds
{
    public const string Standard = "standard";
    public const string Borderless = "borderless";
    public const string Land = "land";
    public const string Planeswalker = "planeswalker";
    public const string Saga = "saga";
    public const string Token = "token";

    public static string For(CustomFace face) =>
        face.Is("Token") ? Token
        : face.Is("Planeswalker") ? Planeswalker
        : face.Is("Saga") ? Saga
        : face.Is("Land") && !face.Is("Creature") ? Land
        : Standard;
}

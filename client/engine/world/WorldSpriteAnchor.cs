namespace Endless.Apple.World;

/// <summary>Sprite coordinates relative to the projected floor diamond center.
/// Elevation and presentation lift are applied once, before any local layer offsets.</summary>
internal static class WorldSpriteAnchor
{
    public const int PlayerHeight = 58;
    public static int Top(int groundY, int height, int lift = 0) => groundY - height - lift;
    public static int PlayerHead(int groundY, int postureOffset, int lift) => Top(groundY, PlayerHeight, lift) + postureOffset;
}

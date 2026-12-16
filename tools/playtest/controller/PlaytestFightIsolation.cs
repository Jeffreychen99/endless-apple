namespace Endless.Apple.Playtest;

/// <summary>Optional gather-clearing guard, checked again on every fight tick.</summary>
public static class PlaytestFightIsolation
{
    public static bool Clear(int playerX,int playerY,int targetX,int targetY,
        IEnumerable<(int X,int Y)> others,int radius)
        =>radius>0 && others.All(n=>Math.Abs(n.X-playerX)+Math.Abs(n.Y-playerY)>radius
            && Math.Abs(n.X-targetX)+Math.Abs(n.Y-targetY)>radius);
}

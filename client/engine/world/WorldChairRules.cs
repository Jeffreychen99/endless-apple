namespace Endless.Apple.World;

/// <summary>Current4e8380: eligible approach sides for chair types40..46.</summary>
public static class WorldChairRules
{
    public static bool IsChair(int type)=>type is >=40 and <=46;
    public static bool CanSit(int type,int playerX,int playerY,int x,int y)
        =>IsChair(type) && (x==playerX && y==playerY-1 && type is 40 or 44 or 46
            || x==playerX+1 && y==playerY && type is 41 or 45 or 46
            || x==playerX-1 && y==playerY && type is 43 or 44 or 46
            || x==playerX && y==playerY+1 && type is 42 or 45 or 46);
}

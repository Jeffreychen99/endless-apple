namespace Endless.Apple.World;

/// <summary>Official 0.4.58 special-tile movement rules; see client/docs/protocol/TILE-COLLISION.md.</summary>
public static class WorldTileRules
{
    public static bool PortalStartsOpen(int type) => type is >=0 and <=252 && type is not (>=3 and <=8);

    // Loader 0x45f70f..0x45fbc0. Unhandled byte values leave both flags clear.
    public static bool Solid(int type) => type is >=1 and <=10 or 56 or 57 or 61 or 62;
    public static bool Interactive(int type) => type is >=40 and <=48 or >=60 and <=62
        or 64 or 67 or >=69 and <=77 or 80 or 82 or 88;
    public static bool Directional(int type) => type is 2 or 3 or 5 or 6;
    public static bool CanOccupy(int type) => type is >=0 and <=252
        && (Directional(type) || !Solid(type) && (!Interactive(type) || type==48));

    // Movement predicate 0x4678a0..0x467aa6: some walls block an edge,
    // not all entry to the square. Projectile checks use a different predicate.
    public static bool CanCross(int source,int destination,int direction)
    {
        if(direction is <0 or >3 || !CanOccupy(destination))return false;
        if(source is 2 or 5 && direction==0 || source is 3 or 6 && direction==3)return false;
        return !(destination is 2 or 5 && direction==2 || destination is 3 or 6 && direction==1);
    }
}

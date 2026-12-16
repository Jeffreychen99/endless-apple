namespace Endless.Apple.Playtest;

/// <summary>Mining-only seated recovery with verified terrain separation and a burst reserve.</summary>
public static class PlaytestMiningRestSafety
{
    public static bool CanRestOnLearnedTile(int hp,int separation,int dangerRadius,bool learned,bool escapeRoom)
        =>hp>0 && learned && escapeRoom && separation>dangerRadius;

    public static bool CanRestLocally(int hp,int maxHp,int largestHit,int nearbyThreats,int? attackSteps,bool damageQuiet)
    {
        if(hp<=0 || maxHp<=0 || !damageQuiet || attackSteps is null or <8)return false;
        var reserve=(int)Math.Ceiling(maxHp*.25);
        // Until current hit evidence is larger, hold a quarter of maximum HP
        // per possible hit. Cover at least two, or every nearby threat's hit.
        var hit=Math.Max(largestHit,reserve);
        return (long)hp-reserve>=(long)Math.Max(2,nearbyThreats)*hit;
    }
}

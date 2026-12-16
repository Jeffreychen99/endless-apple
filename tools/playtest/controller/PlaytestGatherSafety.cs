namespace Endless.Apple.Playtest;

public static class PlaytestGatherSafety
{
    public static bool IsBudgetedHand(string operation,int[]? types,int? reserve)
        =>operation is "walk" or "face" or "collect" && reserve is >0
            && types is {Length:>0} && types.All(t=>t is >=0 and <=2);

    // Observed hand challenge waits two seconds. Six terrain steps leave room
    // for that wait plus command transport at observed guardian walking pace.
    public const int MinimumHandStartSteps=6;
    public static bool CanStartHand(int? attackSteps)=>attackSteps is null or >=MinimumHandStartSteps;
    public static bool HandGuardianClosing(int? attackSteps)=>attackSteps is <=2;
    public static bool HandInterrupted(int hp,int previousHp)=>hp<=0 || hp<previousHp;

    // Budgeted mining reacts to actual HP crossing the requested reserve.
    // A historical or predicted next hit is not a cancellation condition.
    public static bool ShouldStop(int hp,int previousHp,int maxHp,int? reserve,int largestHit)
    {
        if(hp<=0 || maxHp<=0)return true;
        if(reserve is null)return hp<previousHp || hp<Math.Ceiling(maxHp*.4);
        var floor=Math.Max(Math.Ceiling(maxHp*.25),reserve.Value);
        return hp<floor;
    }
}

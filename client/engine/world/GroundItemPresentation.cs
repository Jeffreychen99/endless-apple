using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Finite script-local prop presentation, independent of server-owned items.</summary>
public static class GroundItemPresentation
{
    // Current45a73a..45a7df selects the local prop's100ms countdown.
    public static int LocalDurationMilliseconds(int subtype)=>100*(subtype switch
    {5=>13,6=>24,10=>12,>=11 and <=14=>15,15 or 16 or 18=>35,17=>55,_=>8});
    public static bool LocalActive(WorldGroundItem item,ItemAppearance definition,long now)=>item.AppearedMilliseconds is {} started
        && now>=started && now-started<LocalDurationMilliseconds(definition.Subtype);
}

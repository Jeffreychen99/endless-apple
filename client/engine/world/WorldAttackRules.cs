using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Verified current equipment prerequisites; range and outcomes remain server-owned.</summary>
public static class WorldAttackRules
{
    public static bool IsArrow(ItemAppearance? item) => item is {Subtype:5};

    public static string? Restriction(WorldActor actor,ItemCatalog items)
    {
        // Current4e419e..4e41e6: equipped weapon subtype1 requires offhand
        // subtype5. Guns/lasers/instruments do not inherit this bow-only rule.
        var weapon=items.Find(actor.Equipment.ElementAtOrDefault(3));
        if(weapon is not {Type:10,Subtype:1})return null;
        return IsArrow(items.Find(actor.Equipment.ElementAtOrDefault(4)))
            ?null:"Equip arrows to use this bow.";
    }
}

using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Visual pose selection only; never establishes range, damage or a projectile.</summary>
public static class WeaponPresentation
{
    public static bool UsesShooting(WorldActor actor, ItemCatalog? catalog)
    {
        var id=actor.Equipment.ElementAtOrDefault(3);
        var item=catalog?.Find(id);
        // Current6b2c54 combines6b2c8c (subtypes1..3 or item766)
        // and6b2cdc (subtype13, instruments). The previous mobile subtype1/2
        // check incorrectly sent current Lasergun through melee poses.
        return item is not null && (id==766 || item.Subtype is >=1 and <=3 or 13);
    }
}

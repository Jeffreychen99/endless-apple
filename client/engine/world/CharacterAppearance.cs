using Endless.Apple.Protocol;
using EndlessClient.Rendering.Sprites;

namespace Endless.Apple.World;

/// <summary>Current-server item/actor adapter and asset-availability fallback for pure sprite rules.</summary>
public static class CharacterAppearance
{
    public static CharacterSpriteState Resolve(WorldActor actor,ItemCatalog? catalog=null)
    {
        int Equipment(int slot)=>actor.Equipment.ElementAtOrDefault(slot);
        var boots=catalog?.Find(Equipment(0));var armor=catalog?.Find(Equipment(1));
        var hat=catalog?.Find(Equipment(2));var weapon=catalog?.Find(Equipment(3));
        var shield=catalog?.Find(Equipment(4));
        int Graphic(int slot,ItemAppearance? item)=>catalog is null?Equipment(slot):item?.Graphic??0;
        return new(actor.Direction,actor.Gender,actor.Skin,actor.HairStyle,actor.HairColor,
            Graphic(0,boots),Graphic(1,armor),Graphic(2,hat),Graphic(3,weapon),Graphic(4,shield),hat?.Subtype??0,
            shield?.Subtype is 5 or 6 or 7 or 13,WeaponPresentation.UsesShooting(actor,catalog));
    }

    public static IReadOnlyList<CharacterLayer> Standing(WorldActor actor,ItemCatalog? catalog=null)
        =>CharacterSpriteRules.Standing(Resolve(actor,catalog));

    public static IReadOnlyList<CharacterLayer> Casting(WorldActor actor,ItemCatalog? catalog=null)
        =>CharacterSpriteRules.Casting(Resolve(actor,catalog));

    public static IReadOnlyList<CharacterLayer> Sitting(WorldActor actor,ItemCatalog? catalog=null)
        =>CharacterSpriteRules.Sitting(Resolve(actor,catalog));

    public static IReadOnlyList<CharacterLayer> ChairSitting(WorldActor actor,ItemCatalog? catalog=null)
        =>CharacterSpriteRules.ChairSitting(Resolve(actor,catalog));

    public static IReadOnlyList<CharacterLayer> Walking(WorldActor actor,int frame,ItemCatalog? catalog=null)
        =>CharacterSpriteRules.Walking(Resolve(actor,catalog),frame);

    public static IReadOnlyList<CharacterLayer> Attacking(WorldActor actor,int frame,ItemCatalog? catalog=null,
        Func<CharacterLayer,bool>? hasArtwork=null)
    {
        var state=Resolve(actor,catalog);
        return PreserveWeapon(CharacterSpriteRules.Attacking(state,frame),state,hasArtwork);
    }

    // Some current weapons (including Old Choppy) have completely blank strike
    // resources. Keep the last available held pose, without duplicating a valid
    // split foreground/background strike. This is a visual fallback, not a projectile.
    private static IReadOnlyList<CharacterLayer> PreserveWeapon(
        IReadOnlyList<CharacterLayer> layers, CharacterSpriteState actor,
        Func<CharacterLayer,bool>? hasArtwork)
    {
        if (hasArtwork is null) return layers;
        var weapon = layers.FirstOrDefault(l => l.Archive is 20 or 21);
        if (weapon is null || layers.Any(l => l.Archive is 20 or 21 && hasArtwork(l))) return layers;
        var standing = CharacterSpriteRules.Standing(actor).First(l => l.Archive is 20 or 21);
        var back = actor.Direction is 1 or 2 ? 1 : 0;
        var windup = standing with { Graphic=standing.Graphic-back-1+(int)WeaponSpriteType.SwingFrame1+back*2 };
        var fallback = hasArtwork(windup) ? windup : standing;
        if (!hasArtwork(fallback)) return layers;
        var result = layers.Where(l => l.Archive is not (20 or 21)).ToList();
        result.Insert(0,fallback);
        return result;
    }

}

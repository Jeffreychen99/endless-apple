using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Current extra appearance layers. Shoulder/ground companions use gfx029; wings replace the displayed offhand.</summary>
internal static class CharacterCosmetics
{
    public static IReadOnlyList<CharacterLayer> Compose(WorldActor actor,IReadOnlyList<CharacterLayer> body,ItemCatalog? catalog,CharacterPose pose,int frame)
    {
        if(actor.Mounted && catalog?.Find(actor.Equipment.ElementAtOrDefault(7))?.Graphic is >0)body=CharacterSpriteRules.Riding(CharacterAppearance.Resolve(actor,catalog));
        var shoulder=catalog?.Find(actor.Equipment.ElementAtOrDefault(5));
        var pet=catalog?.Find(actor.Equipment.ElementAtOrDefault(6));
        if(shoulder?.Graphic is not >0 && pet?.Graphic is not >0)return body;
        var layers=body.ToList();var g=actor.Gender;var flip=actor.Direction is 2 or 3;
        // Current5aacac..5aacd8,5ab7b7..5ab9ac: gfx029,40-resource
        // groups with separate normal/mirrored halves; pose offsets are shared.
        var offset=pose switch {CharacterPose.Walking=>2+frame*2,CharacterPose.Attacking=>16+frame*2,CharacterPose.Casting=>10,CharacterPose.Sitting=>20,CharacterPose.ChairSitting=>22,_=>0};
        void Add(ItemAppearance? item,int leftA,int topA,int leftB,int topB)
        {
            if(item?.Graphic is not (>0 and <=362))return;
            var graphic=(item.Graphic-1)*40+1+offset;
            layers.Add(new(29,graphic,leftA,topA,flip));layers.Add(new(29,graphic+1,leftB,topB,!flip));
        }
        Add(shoulder,-19,4-g,-21,5-g);Add(pet,-13,49,-31,49);
        return layers;
    }
}

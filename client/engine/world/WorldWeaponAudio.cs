using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public static class WorldWeaponAudio
{
    // Current69511c..69530e: graphic identity -> four-variant ctrl bank.
    // Classic SFX enums refer to different recordings and cannot replace this.
    public static int? Sound(WorldActor actor,ItemCatalog catalog)
    {
        if(actor.MaxHp>0 && actor.Hp<=0)return null;
        var id=actor.Equipment.ElementAtOrDefault(3);
        if(id==0)return 1;
        return catalog.Find(id) is {} item?ForGraphic(item.Graphic):null;
    }
    public static int ForGraphic(int graphic)=>graphic switch
    {
        0=>1,39 or 40 or 44 or 55=>3,
        42 or 43 or 73 or 100 or 101 or 103 or 118 or 119 or 120 or 123 or 132=>7,
        49=>4,50=>5,74 or 114=>15,95=>11,105=>13,58=>6,126=>14,
        10 or 17=>12,125=>16,_=>2
    };
}

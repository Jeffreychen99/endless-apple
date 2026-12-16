#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static void ConfigureClassResetPreview(GameHudView hud,ItemCatalog items)
    {
        var id=Enumerable.Range(1,items.Count).First(id=>items.Find(id) is {Type:8,EffectTarget:1,InventoryGraphic:>0});
        var item=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
        var bag=new WorldInventory(12,70,[new(id,3){Descriptor=item}]);var classId=1;var pending=false;
        void Refresh(){hud.UpdateInventory(bag);hud.UpdateClassReset(classId);hud.World.AccessibilityLabel=$"Class reset preview · Class {classId} · Reset items {bag.Entries.FirstOrDefault()?.Amount??0}";}
        hud.CanUseItem=chosen=>chosen==item && !pending && bag.Entries.Any(e=>e.Amount>0);
        hud.CanResetClass=(chosen,selected)=>chosen==item && selected is >=1 and <=7 && selected!=classId && !pending;
        hud.ClassResetRequested+=async (chosen,selected)=>
        {
            if(hud.CanResetClass(chosen,selected)!=true)return;pending=true;hud.UpdateItemUseState(true,"Using item…");
            await Task.Delay(800);var result=WorldItemUse.Parse([2,100,..EoWire.Number(8,1),..item.ToArray(),..EoWire.Number(2,4),..EoWire.Number(11,2)]);
            bag=bag.SetAmount(new(item,result.Remaining,result.Weight));Refresh();hud.UpdateItemUseState(true,"Confirming class…");
            await Task.Delay(500);classId=selected;pending=false;hud.UpdateItemUseState(false,"Class changed.");Refresh();
        };
        Refresh();hud.ShowInventory();
    }
}
#endif

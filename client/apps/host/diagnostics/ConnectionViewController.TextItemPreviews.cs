#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static void ConfigureTextItemPreview(GameHudView hud,ItemCatalog items,bool love)
    {
        var target=love?2:1;
        var id=Enumerable.Range(1,items.Count).First(id=>items.Find(id) is {Type:33,InventoryGraphic:>0} item && item.EffectTarget==target);
        var item=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
        var bag=new WorldInventory(12,70,[new(id,3){Descriptor=item}]);var pending=false;
        void Refresh(){hud.UpdateInventory(bag);hud.World.AccessibilityLabel=$"Text item preview · Items {bag.Entries.FirstOrDefault()?.Amount??0}";}
        hud.CanUseItem=chosen=>chosen==item && !pending && bag.Entries.Any(e=>e.Amount>0);
        hud.TextItemRequested+=async (chosen,text)=>
        {
            if(hud.CanUseItem(chosen)!=true || WorldTextItem.Validate(text) is not null)return;
            pending=true;hud.UpdateItemUseState(true,"Using item…");await Task.Delay(800);
            var result=WorldItemUse.Parse([2,100,..EoWire.Number(33,1),..item.ToArray(),..EoWire.Number(2,4),..EoWire.Number(11,2),..EoWire.Number(target,1)]);
            bag=bag.SetAmount(new(item,result.Remaining,result.Weight));pending=false;
            hud.UpdateItemUseState(false,love?"Message delivered.":"Title changed.");Refresh();
        };
        Refresh();hud.ShowInventory();
    }
}
#endif

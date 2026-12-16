#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private static void ConfigureDocumentPreview(GameHudView hud,ItemCatalog items)
    {
        var id=Enumerable.Range(1,items.Count).First(id=>items.Find(id) is {Type:34,EffectTarget:2});
        var descriptor=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
        var bag=new WorldInventory(12,70,[new(id,3){Descriptor=descriptor}]);var pending=false;var revision=0;
        hud.UpdateInventory(bag);hud.ShowInventory();hud.CanUseItem=item=>item==descriptor && !pending && bag.Entries.Count>0;
        hud.UseRequested+=item=>
        {
            if(pending || item!=descriptor)return;
            pending=true;hud.UpdateItemUseState(true,"Reading document…");NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.6),_=>
            {
                var amount=bag.Entries[0].Amount;bag=bag.SetAmount(new(descriptor,amount-1,11));pending=false;
                hud.UpdateInventory(bag);hud.UpdateItemUseState(false,"Document read.");hud.UpdateDocument(new(descriptor,2,0,++revision),true);
            });
        };
    }
}
#endif

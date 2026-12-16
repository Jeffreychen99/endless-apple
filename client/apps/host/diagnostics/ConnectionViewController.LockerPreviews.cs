#if DEBUG
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static Action ConfigureLockerPreview(GameHudView hud,ItemCatalog catalog)
    {
        int Id(string name)=>Enumerable.Range(1,catalog.Count).First(id=>catalog.Find(id)?.Name==name);
        ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
        var rock=Item(Id("Mini Rock"));var apple=Item(Id("Apple"));
        WorldInventory bag=new(20,70,[new(rock.ItemId,8){Descriptor=rock},new(apple.ItemId,3){Descriptor=apple}]);
        WorldLocker locker=new(7,7,1000,24,20,70,[new(rock,5),new(apple,4)]);
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--locker-equipment-preview"))
        {var quiver=Item(Id("Broken Quiver"));bag=bag.Add(quiver,1,20,70);}
        var pending=false;var visible=true;var readOnly=NSProcessInfo.ProcessInfo.Arguments.Contains("--locker-readonly-preview");
        string? status=readOnly?"Locker contents · read only":"Locker opened.";
        bool Can(ItemDescriptor item,int amount,bool withdraw)=>!pending && !readOnly && amount is >0 and <=16194276
            && (withdraw?locker.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount):bag.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount));
        void Refresh(){hud.UpdateInventory(bag);hud.UpdateLocker(locker,bag,!readOnly,pending,status,visible);}
#if MACCATALYST
        var transfersSent=0;
#endif
        hud.CanTransferLocker=Can;
        hud.LockerClosed+=()=>{visible=false;Refresh();};
        hud.LockerTransferRequested+=(item,amount,withdraw)=>
        {
            if(!Can(item,amount,withdraw))return;
#if MACCATALYST
            transfersSent++;
#endif
            pending=true;status=withdraw?"Withdrawing…":"Depositing…";Refresh();
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>
            {
                var owned=bag.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                var stored=locker.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                bag=withdraw && owned==0?bag.Add(item,amount,22,bag.Capacity)
                    :bag.SetAmount(new(item,owned+(withdraw?amount:-amount),withdraw?22:18));
                var entries=locker.Entries.Where(e=>e.Descriptor!=item).ToList();
                var next=stored+(withdraw?-amount:amount);if(next>0)entries.Add(new(item,next));
                locker=locker with {Entries=entries,Weight=bag.Weight};pending=false;
                status=withdraw?"Withdrawal complete.":"Deposit complete.";Refresh();
            });
        };
        hud.ShowInventory();Refresh();
#if MACCATALYST
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--locker-drop-proof"))
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),
                _=>hud.VerifyDesktopLockerDrop(new InventoryEntry(rock.ItemId,5){Descriptor=rock},readOnly,()=>transfersSent));
#endif
        return Refresh;
    }
}
#endif

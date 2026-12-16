#if DEBUG
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static void ConfigureBoardPreview(GameHudView hud)
    {
        var board=new WorldBoard(34,0,0,[new(11,"Town Herald","News from Aeven"),new(12,"Traveler","The northern road")]);
        WorldBoardPost? post=null;var pending=false;var visible=true;string? status=null;
        void Refresh()=>hud.UpdateBoard(board,post,pending?"Loading…":status,pending,visible);
        hud.CanDeleteBoardPost=(current,entry)=>NSProcessInfo.ProcessInfo.Arguments.Contains("--board-moderation-preview") && visible && !pending && ReferenceEquals(board,current) && board.Entries.Any(e=>ReferenceEquals(e,entry));
        hud.BoardDeleteRequested+=(current,entry)=>
        {
            if(hud.CanDeleteBoardPost(current,entry)!=true)return;pending=true;Refresh();
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.8),_=>{board=board with {Entries=board.Entries.Where(e=>e.Id!=entry.Id).ToArray()};pending=false;post=null;status="Notice deleted.";Refresh();});
        };
        hud.CanWriteBoard=()=>visible && !pending;
        hud.BoardWriteRequested+=(original,draft)=>
        {
            if(!ReferenceEquals(board,original) || pending || draft.Validate() is not null)return;
            pending=true;Refresh();NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.8),_=>
            {board=board with {Entries=board.Entries.Concat(new[]{new WorldBoardEntry(13,"Preview",draft.Title)}).ToArray()};pending=false;post=null;status="Notice posted.";Refresh();});
        };
        hud.BoardClosed+=()=>{visible=false;Refresh();};
        hud.BoardPostRequested+=id=>
        {
            pending=true;post=null;Refresh();
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.6),_=>
            {pending=false;post=new(id,id==13?"First line\rSecond line":id==11?"Welcome to Aeven!\n\nThe market is open. Visit the square to meet other travelers.":"Snow covers the road to the north. Travel carefully.");Refresh();});
        };
        Refresh();
#if MACCATALYST
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--board-desktop-proof"))
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(400),_=>hud.PreviewDesktopBoard());
#endif
    }
    private static Action ConfigureChestPreview(GameHudView hud,ItemCatalog catalog)
    {
        int Id(string name)=>Enumerable.Range(1,catalog.Count).First(id=>catalog.Find(id)?.Name==name);
        ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
        var rock=Item(Id("Mini Rock"));var apple=Item(Id("Apple"));
        WorldInventory bag=new(20,70,[new(rock.ItemId,8){Descriptor=rock},new(apple.ItemId,3){Descriptor=apple}]);
        WorldChest chest=new(7,7,[new(rock,5),new(apple,4)]);
        var pending=false;var visible=true;string? status="Chest opened.";
        bool Can(ItemDescriptor item,int amount,bool take)=>!pending && amount is >0 and <=16194276
            && (take?chest.Entries.Any(e=>e.Descriptor==item && e.Amount==amount):bag.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount));
        WorldChestInformation? information=NSProcessInfo.ProcessInfo.Arguments.Contains("--chest-information-preview")?
            WorldChestInformation.Parse([24,235,1,1,1,..EoWire.Number(apple.ItemId,2),..EoWire.Number(3,1),..EoWire.Number(7,2),..EoWire.Number(50,2),..EoWire.Number(12500,3)]):null;
        void Refresh(){hud.UpdateInventory(bag);hud.UpdateChest(chest,bag,pending,status,visible,information:information);}
#if MACCATALYST
        var transfersSent=0;
#endif
        hud.CanTransferChest=Can;hud.ChestClosed+=()=>{visible=false;Refresh();};
        hud.ChestTransferRequested+=(item,amount,take)=>
        {
            if(!Can(item,amount,take))return;
#if MACCATALYST
            transfersSent++;
#endif
            pending=true;status=take?"Taking items…":"Depositing…";Refresh();
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>
            {
                var owned=bag.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                var stored=chest.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                bag=bag.SetAmount(new(item,owned+(take?amount:-amount),take?22:18));
                var entries=chest.Entries.Where(e=>e.Descriptor!=item).ToList();
                var next=stored+(take?-amount:amount);if(next>0)entries.Add(new(item,next));
                chest=chest with {Entries=entries};pending=false;status=take?"Items taken.":"Deposit complete.";Refresh();
            });
        };
        hud.ShowInventory();Refresh();
#if MACCATALYST
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--chest-drop-proof"))
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyDesktopChestDrop(new InventoryEntry(rock.ItemId,5){Descriptor=rock},()=>transfersSent));
#endif
        return Refresh;
    }
}
#endif

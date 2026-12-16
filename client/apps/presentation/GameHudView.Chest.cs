using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private LockerView chestView=null!;
    private string? lastChestStatus;
    private WorldChest? projectedChest;
    private WorldLocker? projectedContents;
    public event Action? ChestClosed;
    public event Action<ItemDescriptor,int,bool>? ChestTransferRequested;
    public Func<ItemDescriptor,int,bool,bool>? CanTransferChest {get;set;}
    private void SetupChest(string root)
    {
        chestView=new LockerView(root,itemCatalog,chest:true);AddSubview(chestView);
        chestView.Closed+=()=>{if(quantityIsChest)quantityView.Hide();ChestClosed?.Invoke();};
        chestView.TransferRequested+=ReviewChestTransfer;
#if MACCATALYST
        BindDesktopStorageDrops(chestView);
#endif
    }
    private void ReviewChestTransfer(InventoryEntry entry,bool take)
    {
        StopControls();TransferOpened?.Invoke();quantityIsChest=true;quantityIsTrade=quantityIsLocker=false;
        quantityView.Show(entry,itemCatalog.Find(entry.ItemId)?.Name??"Item",take?ItemQuantityAction.ChestTake:ItemQuantityAction.ChestDeposit,
            (item,amount)=>ChestTransferRequested?.Invoke(item,amount,take));BringSubviewToFront(quantityView);
    }
    public void UpdateChest(WorldChest? chest,WorldInventory? bag,bool pending,string? status,bool visible,bool unsupported=false,
        WorldChestInformation? information=null,string? informationIssue=null)
    {
        visible&=!sceneLocked;
        if(chestView.Hidden && visible)
        {
            DismissChatKeyboard();StopControls();DismissPlayerOptions();TransferOpened?.Invoke();quantityView.Hide();
#if MACCATALYST
            ShowInventory();
#endif
        }
        if(!ReferenceEquals(chest,projectedChest))
        {projectedChest=chest;projectedContents=chest is null?null:new WorldLocker(chest.X,chest.Y,0,0,bag?.Weight??0,bag?.Capacity??0,
            chest.Entries.Select(e=>new LockerEntry(e.Descriptor,e.Amount)).ToArray());}
        var listing=projectedContents;
        if(quantityIsChest){quantityView.UpdateLocker(listing,unsupported);if(!visible || pending)quantityView.Hide();}
        chestView.Update(listing,bag,true,pending,status,visible,CanTransferChest,information,informationIssue);
        if(visible){BringSubviewToFront(chestView);if(!quantityView.Hidden)BringSubviewToFront(quantityView);}
        if(!visible && status!=lastChestStatus)SetWorldNotice(status,NoticeSource.Chest,pending || unsupported);
        lastChestStatus=status;
    }
}

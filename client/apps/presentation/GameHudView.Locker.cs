using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private LockerView lockerView=null!;
    private string? lastLockerStatus;
    public event Action? LockerClosed;
    public event Action<ItemDescriptor,int,bool>? LockerTransferRequested;
    public Func<ItemDescriptor,int,bool,bool>? CanTransferLocker {get;set;}
    private void SetupLocker(string root)
    {
        lockerView=new LockerView(root,itemCatalog);AddSubview(lockerView);
        lockerView.Closed+=()=>{if(quantityIsLocker)quantityView.Hide();LockerClosed?.Invoke();};
        lockerView.TransferRequested+=ReviewLockerTransfer;
#if MACCATALYST
        BindDesktopStorageDrops(lockerView);
#endif
    }
    private void ReviewLockerTransfer(InventoryEntry entry,bool withdraw)
    {
        StopControls();TransferOpened?.Invoke();
        if(entry.Amount==1 && entry.Descriptor is {} single)
        {LockerTransferRequested?.Invoke(single,1,withdraw);return;}
        quantityIsLocker=true;quantityIsTrade=quantityIsChest=false;
        quantityView.Show(entry,itemCatalog.Find(entry.ItemId)?.Name??"Item",withdraw?ItemQuantityAction.Withdraw:ItemQuantityAction.Deposit,
            (item,amount)=>LockerTransferRequested?.Invoke(item,amount,withdraw));BringSubviewToFront(quantityView);
    }
    public void UpdateLocker(WorldLocker? locker,WorldInventory? bag,bool physical,bool pending,string? status,bool visible,bool unsupported=false)
    {
        visible&=!sceneLocked;
        if(lockerView.Hidden && visible)
        {
            DismissChatKeyboard();StopControls();DismissPlayerOptions();TransferOpened?.Invoke();quantityView.Hide();
#if MACCATALYST
            if(physical)ShowInventory();
#endif
        }
        if(quantityIsLocker){quantityView.UpdateLocker(locker,unsupported || !physical);if(!visible || pending)quantityView.Hide();}
        lockerView.Update(locker,bag,physical,pending,status,visible,CanTransferLocker);
        if(visible && tradeView.Hidden){BringSubviewToFront(lockerView);if(!quantityView.Hidden)BringSubviewToFront(quantityView);}
        if(!visible && status!=lastLockerStatus)SetWorldNotice(status,NoticeSource.Locker,pending || unsupported);
        lastLockerStatus=status;
    }
}

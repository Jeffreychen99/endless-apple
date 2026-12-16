#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private bool desktopTradeWasActive;
    internal Func<ItemDescriptor,int,bool>? CanOfferDesktopTrade {get;set;}

    private bool DesktopTransferInputAvailable=>!sceneLocked && quantityView.Hidden &&
        Window?.RootViewController?.PresentedViewController is null;
    private bool DesktopBagContains(CGPoint point,UIView source)=>!drawer.Hidden && !inventory.Hidden &&
        inventory.Bounds.Contains(inventory.ConvertPointFromView(point,source));
    private bool DesktopTransferInventoryPoint(CGPoint point,UIView source)
        =>DesktopTransferInputAvailable && DesktopBagContains(point,source) && modals.FrontVisible(this)==source;

    private void BindDesktopStorageDrops(LockerView storage)
    {
        storage.InventoryPassThrough=point=>DesktopTransferInventoryPoint(point,storage);
        storage.DesktopBagDrop=point=>DesktopTransferInputAvailable && Window is {} window &&
            DesktopBagContains(point,window) && modals.FrontVisible(this)==storage;
    }

    private bool DropOnDesktopTransfer(ItemDescriptor item,CGPoint point)
    {
        if(tradeView.Hidden && chestView.Hidden && lockerView.Hidden && auctionView.Hidden)return false;
        if(!DesktopTransferInputAvailable || currentInventory?.Entries.FirstOrDefault(entry=>entry.Descriptor==item) is not {} entry)
            return true;
        var front=modals.FrontVisible(this);
        if(front==tradeView && tradeView.IsDesktopOwnOfferPoint(point) && CanOfferDesktopTrade?.Invoke(item,1)==true)
            ReviewTradeOffer(entry);
        else if(front==chestView && chestView.IsDesktopStoragePoint(point) && CanTransferChest?.Invoke(item,1,false)==true)
            ReviewChestTransfer(entry,false);
        else if(front==lockerView && lockerView.IsDesktopStoragePoint(point) && CanTransferLocker?.Invoke(item,1,false)==true)
            ReviewLockerTransfer(entry,false);
        else if(front==auctionView && auctionView.IsSaleDropPoint(point) && marketSellingInventory is {} saleInventory &&
            ReferenceEquals(saleInventory,currentInventory))
            SelectSaleItem(saleInventory,entry);
        return true;
    }

#if DEBUG
    private CGPoint VerifyDesktopInventoryReachability()
    {
        SetNeedsLayout();LayoutIfNeeded();
        var start=inventory.ConvertPointToView(new CGPoint(inventory.Bounds.GetMidX(),inventory.Bounds.GetMidY()),this);
        if(HitTest(start,null) is not {} hit || hit!=inventory && !hit.IsDescendantOfView(inventory))
            throw new InvalidOperationException("The exchange window blocks its inventory.");
        return ConvertPointToView(start,Window);
    }

    internal void VerifyDesktopChestDrop(InventoryEntry stored,Func<int> sent)
    {
        var bagPoint=VerifyDesktopInventoryReachability();
        DropOnDesktopTransfer(stored.Descriptor!,chestView.DesktopStorageCenter());
        if(quantityView.Hidden || !quantityIsChest)throw new InvalidOperationException("Expected a shared chest deposit review.");
        CaptureDesktopPreview("eo-chest-drop-review-offline");
        if(!DismissDesktopExchange() || !quantityView.Hidden)throw new InvalidOperationException("Expected Escape to dismiss the deposit.");
        chestView.PreviewDesktopStorageTake(stored,bagPoint);
        if(quantityView.Hidden || !quantityIsChest || sent()!=0)
            throw new InvalidOperationException("Taking a stack must wait for explicit review.");
        CaptureDesktopPreview("eo-chest-take-review-offline");
        if(!DismissDesktopExchange() || !quantityView.Hidden || sent()!=0)
            throw new InvalidOperationException("Expected Escape to dismiss the withdrawal.");
        Console.WriteLine("PASS: desktop chest inventory reachability, deposit and whole-stack withdrawal review.");
    }

    internal void VerifyDesktopLockerDrop(InventoryEntry stored,bool readOnly,Func<int> sent)
    {
        SetNeedsLayout();LayoutIfNeeded();
        var bagPoint=readOnly?CGPoint.Empty:VerifyDesktopInventoryReachability();
        DropOnDesktopTransfer(stored.Descriptor!,lockerView.DesktopStorageCenter());
        if(readOnly)
        {
            if(!quantityView.Hidden || sent()!=0)throw new InvalidOperationException("Remote locker accepted a deposit.");
            Console.WriteLine("PASS: desktop remote locker blocks inventory transfers.");
            return;
        }
        if(quantityView.Hidden || !quantityIsLocker || sent()!=0)
            throw new InvalidOperationException("Expected a physical locker deposit amount.");
        if(!DismissDesktopExchange() || !quantityView.Hidden)
            throw new InvalidOperationException("Escape did not dismiss the locker deposit.");
        lockerView.PreviewDesktopStorageTake(stored,bagPoint);
        if(quantityView.Hidden || !quantityIsLocker || sent()!=0)
            throw new InvalidOperationException("Expected a physical locker withdrawal amount.");
        CaptureDesktopPreview("eo-locker-drop-review-offline");
        if(!DismissDesktopExchange() || !quantityView.Hidden || sent()!=0)
            throw new InvalidOperationException("Escape did not dismiss the locker withdrawal.");
        Console.WriteLine("PASS: desktop physical locker accepts bidirectional drops and reviews amounts.");
    }

    internal void VerifyDesktopTradeDrop(ItemDescriptor item,Func<int> sent)
    {
        VerifyDesktopInventoryReachability();
        DropOnDesktopTransfer(item,tradeView.DesktopOfferCenter(false));
        if(!quantityView.Hidden || sent()!=0)throw new InvalidOperationException("The partner's offer is not a drop target.");
        DropOnDesktopTransfer(item,tradeView.DesktopOfferCenter(true));
        if(quantityView.Hidden || sent()!=0)throw new InvalidOperationException("A bag drop must review quantity before sending.");
        CaptureDesktopPreview("eo-trade-drop-review-offline");
        if(!DismissDesktopExchange() || !quantityView.Hidden || sent()!=0)
            throw new InvalidOperationException("Escape must cancel the trade amount.");
        Console.WriteLine("PASS: desktop trade inventory reachability, own-side drop review, and cancellation.");
    }
#endif
}
#endif

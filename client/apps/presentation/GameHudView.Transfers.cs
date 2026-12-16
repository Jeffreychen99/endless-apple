using UIKit;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private TradeView tradeView=null!;
    private ItemQuantityView quantityView=null!;
    private UIButton dropButton=null!,discardButton=null!;
    private int visibleTradeRevision=-1;
    private bool quantityIsTrade,quantityIsLocker,quantityIsChest;
    public Func<int,bool>? CanRequestPlayerTrade {get;set;}
    public Func<int,bool>? CanAcceptPlayerTrade {get;set;}
    public Func<ItemDescriptor,int,bool>? CanDropItem {get;set;}
    public Func<ItemDescriptor,int,bool>? CanDiscardItem {get;set;}
    public event Action<ItemDescriptor,int>? DiscardRequested;
#if MACCATALYST
    internal Func<bool>? GroundDropRestricted {get;set;}
#endif
    public event Action<int>? PlayerTradeRequested,TradeInvitationAccepted;
    public event Action<ItemDescriptor,int>? TradeOfferRequested,DropRequested;
    public event Action<ItemDescriptor>? TradeOfferRemoved;
    public event Action<int,int>? TradeAgreementRequested;
    public event Action? TradeCanceled,TradeClosed,TransferOpened;
    public void CancelItemChoices()=>modals.CancelChoices();
    private void SetupTransfers(string root)
    {
        tradeView=new TradeView(root,itemCatalog);quantityView=new ItemQuantityView(root);
        playerOptions.CanTrade=id=>CanRequestPlayerTrade?.Invoke(id)==true;
        playerOptions.TradeRequested+=actor=>{StopControls();TransferOpened?.Invoke();PlayerTradeRequested?.Invoke(actor.Id);};
        tradeView.AcceptRequested+=id=>TradeInvitationAccepted?.Invoke(id);
        tradeView.CancelRequested+=()=>TradeCanceled?.Invoke();tradeView.CloseRequested+=()=>TradeClosed?.Invoke();
        tradeView.RemoveRequested+=item=>TradeOfferRemoved?.Invoke(item);
        tradeView.AgreementRequested+=(stage,revision)=>TradeAgreementRequested?.Invoke(stage,revision);
        tradeView.OfferRequested+=ReviewTradeOffer;
#if MACCATALYST
        tradeView.InventoryPassThrough=point=>DesktopTransferInventoryPoint(point,tradeView);
#endif
        dropButton=Button("Drop",()=>
        {
#if MACCATALYST
            if(GroundDropRestricted?.Invoke()==true)
            {
                UpdateWorldMessage(dialogs?.Find(173)?.Text??"Items cannot be dropped on this map.");
                return;
            }
#endif
            if(currentInventory?.Entries.FirstOrDefault(e=>e.Descriptor==selectedDescriptor) is not {} entry || CanDropItem?.Invoke(entry.Descriptor!,1)!=true)return;
            StopControls();TransferOpened?.Invoke();quantityIsTrade=quantityIsLocker=quantityIsChest=false;
            quantityView.Show(entry,itemCatalog.Find(entry.ItemId)?.Name??"Item",true,(item,amount)=>DropRequested?.Invoke(item,amount));
            BringSubviewToFront(quantityView);
        });
        dropButton.AccessibilityIdentifier="inventory-drop";dropButton.AccessibilityLabel="Drop selected item";
        // Keep the image alive in the HUD's existing artwork collection.
        var dropArt=new DesktopHudArt(root).Button();images.Add(dropArt);dropButton.SetBackgroundImage(dropArt,UIControlState.Normal);dropButton.BackgroundColor=UIColor.Clear;dropButton.Layer.BorderWidth=0;
        discardButton=Button("Discard",()=>
        {
            if(currentInventory?.Entries.FirstOrDefault(e=>e.Descriptor==selectedDescriptor) is not {} entry
                || CanDiscardItem?.Invoke(entry.Descriptor!,1)!=true)return;
            StopControls();TransferOpened?.Invoke();quantityIsTrade=quantityIsLocker=quantityIsChest=false;
            quantityView.Show(entry,itemCatalog.Find(entry.ItemId)?.Name??"Item",ItemQuantityAction.Discard,
                (item,amount)=>DiscardRequested?.Invoke(item,amount));
            BringSubviewToFront(quantityView);
        });
        discardButton.AccessibilityIdentifier="inventory-discard";discardButton.AccessibilityLabel="Discard selected item permanently";
        discardButton.SetBackgroundImage(dropArt,UIControlState.Normal);discardButton.BackgroundColor=UIColor.Clear;discardButton.Layer.BorderWidth=0;
        drawer.AddSubviews(dropButton,discardButton);AddSubviews(tradeView,quantityView);
        RefreshDropAction();
    }
    private void ReviewTradeOffer(InventoryEntry entry)
    {
        quantityIsTrade=true;quantityIsLocker=quantityIsChest=false;
        quantityView.Show(entry,itemCatalog.Find(entry.ItemId)?.Name??"Item",false,
            (item,amount)=>TradeOfferRequested?.Invoke(item,amount));
        BringSubviewToFront(quantityView);
    }

    private void RefreshDropAction()
    {
        if(dropButton is null)return;
        var hidden=selected!="Bag" || selectedDescriptor is null;
        if(dropButton.Hidden!=hidden){dropButton.Hidden=hidden;SetNeedsLayout();}
        var enabled=!inventoryUnsupported && selectedDescriptor is {} item && CanDropItem?.Invoke(item,1)==true;
#if MACCATALYST
        var blocked=!hidden && GroundDropRestricted?.Invoke()==true;
        enabled|=blocked;
        var hint=blocked?"Items cannot be dropped on this map.":null;
        if(dropButton.AccessibilityHint!=hint)dropButton.AccessibilityHint=hint;
#endif
        dropButton.Enabled=enabled;
        if(discardButton.Hidden!=hidden){discardButton.Hidden=hidden;SetNeedsLayout();}
        discardButton.Enabled=!inventoryUnsupported && selectedDescriptor is {} discard && CanDiscardItem?.Invoke(discard,1)==true;
    }
    public void UpdateTrade(WorldTradeState trade,WorldInventory? bag,string? status,bool pending,bool unconfirmed,bool visible,Func<int,int,bool>? canAgree)
    {
        visible&=!sceneLocked;
        if(sceneLocked)quantityView.Hide();
        var opening=tradeView.Hidden && visible;
        if(visibleTradeRevision!=trade.Revision)
        {visibleTradeRevision=trade.Revision;if(quantityIsTrade)quantityView.Hide();}
        if(!visible && quantityIsTrade)quantityView.Hide();
        if(opening){DismissChatKeyboard();StopControls();DismissPlayerOptions();TransferOpened?.Invoke();if(!quantityIsTrade)quantityView.Hide();}
#if MACCATALYST
        if(visible && trade.Active && !desktopTradeWasActive)
        {
            if(PaperdollOpen)ClosePaperdoll();
            ShowInventory();
        }
        desktopTradeWasActive=visible && trade.Active;
#endif
        tradeView.Update(trade,bag,status,pending,unconfirmed,visible,canAgree,CanAcceptPlayerTrade);
        playerOptions.RefreshTrade();
        if(!tradeView.Hidden){BringSubviewToFront(tradeView);if(!quantityView.Hidden)BringSubviewToFront(quantityView);}
        if(unconfirmed && !visible)SetWorldNotice(status,NoticeSource.Trade,true);
        else SetWorldNotice(null,NoticeSource.Trade);
        RefreshDropAction();
    }
    private string? dropStatus;
    private bool dropPending;
    public void UpdateDrop(string? status,bool pending)
    {
        if(pending && !dropPending)StopControls();
        if(status!=dropStatus || pending!=dropPending)SetWorldNotice(status,NoticeSource.Drop,pending);
        dropStatus=status;dropPending=pending;RefreshDropAction();
    }
}

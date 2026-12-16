using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    public event Action<bool>? SitRequested;
    public event Action<ItemDescriptor>? EquipRequested;
    public event Action<ItemDescriptor>? InventoryItemSelected;
    public event Action<ItemDescriptor>? UseRequested;
    public Func<ItemDescriptor,bool>? CanUseItem {get;set;}
    private bool itemUsePending;
    private string? itemUseMessage;
    public void UpdateItemUseState(bool pending,string? message)
    {
        var changed=itemUsePending!=pending || itemUseMessage!=message;
        itemUsePending=pending;
        UpdateFrontItemUse();
        classResetView?.Update(currentInventory,pending,ownClass);textItemView?.Update(currentInventory,pending);
        if(pending){StopControls();joystick.CanMove=false;if(controls.ViewWithTag(10) is UIButton attack)attack.Enabled=false;}
        itemUseMessage=message;
        if(changed)SetWorldNotice(message,NoticeSource.ItemUse,pending);
        RefreshEquipmentAction();
    }
    public Func<ItemDescriptor,bool>? CanEquipItem {get;set;}
    public Func<EquipmentSlot,ItemDescriptor,bool>? CanUnequipItem {get;set;}
    public event Action<EquipmentSlot,ItemDescriptor>? UnequipRequested;
    private readonly UIButton equipWeapon,styleEquip;
    public Func<ItemDescriptor,bool>? CanStyleEquipItem {get;set;}
    public event Action<ItemDescriptor>? StyleEquipRequested;
    private ItemDescriptor? selectedDescriptor;
    private bool equipmentPending;
    private bool lastPosturePending;
    private bool canChangePosture;
    private readonly UIImage sitGlyph,standGlyph;
    private readonly UIImageView postureGlyph=new(){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};
    private string? equipmentMessage,postureMessage;
    public void UpdateActionState(bool canChangePosture,bool posturePending,string? postureStatus,bool equipPending,string? equipStatus)
    {
        this.canChangePosture=canChangePosture;
        // In-flight steps gate dispatch, not appearance: avoid flashing a disabled
        // button on every D-pad step. Actual posture/equipment requests stay disabled.
        sit.Enabled=!sceneLocked && currentPlayer is {Hp:>0} && !posturePending && !equipPending;
        if(posturePending || equipPending)
        {
            // A held direction that requested standing survives only this posture
            // acknowledgement. All other posture/equipment actions cancel input.
            if(equipPending || !movementStanding || !joystick.IsHeld)StopControls();
            else StopAttack();
            joystick.CanMove=false;
            if(controls.ViewWithTag(10) is UIButton attack)attack.Enabled=false;
        }
        if(movementStanding && !posturePending && postureStatus is not null)StopControls();
        sit.AccessibilityValue=posturePending?postureStatus:currentPlayer?.Sitting==true?"Sitting":"Standing";
        if(postureMessage!=postureStatus || lastPosturePending!=posturePending)SetWorldNotice(postureStatus,NoticeSource.Posture,posturePending);
        postureMessage=postureStatus;lastPosturePending=posturePending;
        var equipmentChanged=equipmentMessage!=equipStatus || equipmentPending!=equipPending;
        equipmentPending=equipPending;
        equipmentMessage=equipStatus;
        if(equipmentChanged)SetWorldNotice(equipStatus,NoticeSource.Equipment,equipPending);
        if(PaperdollOpen && inspectedActor is null && equipmentChanged)characterDetails.SetStatus(equipStatus);
        RefreshEquipmentAction();
    }
    private readonly PresentationValue<(bool StyleHidden,bool StyleEnabled,bool Hidden,bool Enabled,string Title,string Label)> itemActions=new();
#if DEBUG
    private int itemActionPresentations;
#endif
    private void RefreshEquipmentAction()
    {
        var type=selectedDescriptor is {} item?itemCatalog.Find(item.ItemId)?.Type??0:0;
        var usable=WorldItemUse.SupportsItem(type,selectedDescriptor is {} useItem?itemCatalog.Find(useItem.ItemId)?.EffectTarget:null);
        var styleHidden=selected!="Bag" || selectedDescriptor is null || EquipmentRules.StyleSlot(type) is null;
        var styleEnabled=selectedDescriptor is {} styleItem && CanStyleEquipItem?.Invoke(styleItem)==true;
        var hidden=selected!="Bag" || selectedDescriptor is null || (!usable && EquipmentRules.Slots(type).Count==0);
        var enabled=!inventoryUnsupported && !equipmentPending && !itemUsePending && selectedDescriptor is {} selectedItem
            && (usable?CanUseItem?.Invoke(selectedItem)==true:CanEquipItem?.Invoke(selectedItem)==true);
        var title=usable?(itemUsePending?"Using…":type==48?"Open":"Use"):(equipmentPending?"Equipping…":"Equip");
        var label=usable?"Use selected item":"Equip selected item";
        // Readiness delegates stay live; only unchanged native presentation is skipped.
        if(itemActions.Changed((styleHidden,styleEnabled,hidden,enabled,title,label)))
        {
            var geometryChanged=styleEquip.Hidden!=styleHidden || equipWeapon.Hidden!=hidden;
            styleEquip.Hidden=styleHidden;styleEquip.Enabled=styleEnabled;
            equipWeapon.Hidden=hidden;equipWeapon.Enabled=enabled;
            equipWeapon.SetTitle(title,UIControlState.Normal);equipWeapon.AccessibilityLabel=label;
#if DEBUG
            itemActionPresentations++;
#endif
            if(geometryChanged)SetNeedsLayout();
        }
        RefreshDropAction();
    }
    private void ActivateInventoryItem(ItemDescriptor item)
    {
        if(WorldItemUse.SupportsItem(itemCatalog.Find(item.ItemId)?.Type,itemCatalog.Find(item.ItemId)?.EffectTarget))
        {
            if(CanUseItem?.Invoke(item)==true)
            {
                if(itemCatalog.Find(item.ItemId) is {Type:40}){ShowFrontItemUse(item);return;}
                if(itemCatalog.Find(item.ItemId) is {Type:34}){ShowDocumentReview(item);return;}
                if(itemCatalog.Find(item.ItemId) is {Type:33,EffectTarget:var target}){ShowTextItem(item,target);return;}
                if(itemCatalog.Find(item.ItemId) is {Type:8,EffectTarget:1}){ShowClassReset(item);return;}
                if(itemCatalog.Find(item.ItemId)?.Type is 6 or 8 or 31 or 32 or 35 or 42 or 44 or 45 && currentInventory?.Entries.FirstOrDefault(e=>e.Descriptor==item) is {} entry)
                {
                    TransferOpened?.Invoke();quantityIsTrade=quantityIsLocker=quantityIsChest=false;
                    quantityView.Show(entry,itemCatalog.Find(item.ItemId)!.Name,ItemQuantityAction.Use,(chosen,_)=>UseRequested?.Invoke(chosen),itemCatalog.Find(item.ItemId)?.Type switch {8=>"All stat points will be reset. This consumes one item.",42=>"This consumes one book to increase your character’s knowledge.",31=>"This consumes one hair tool and changes your hairstyle.",32=>"This consumes one potion and removes cursed equipment.",45=>"This consumes one potion for a visual effect.",_=>null});
                    BringSubviewToFront(quantityView);
                }
                else UseRequested?.Invoke(item);
            }
            else UpdateWorldMessage("Cannot use this item right now.",true);
        }
        else if(CanEquipItem?.Invoke(item)==true)EquipRequested?.Invoke(item);
        else UpdateWorldMessage(EquipmentRules.Slots(itemCatalog.Find(item.ItemId)?.Type??0).Count>0
            ?"Equipment is busy or this item is already equipped in every compatible slot.":"This item cannot be used here yet.",true);
    }
}

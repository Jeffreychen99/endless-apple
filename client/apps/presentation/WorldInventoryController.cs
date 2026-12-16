using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>One HUD/session's item, equipment and posture bindings; owns no transport or timers.</summary>
internal sealed class WorldInventoryController
{
    private readonly RechargedWorldState state;
    private readonly GameHudView hud;
    private readonly ItemCatalog items;
    internal WorldInventoryController(RechargedWorldState state,GameHudView hud,ItemCatalog items,ClassCatalog classes,Action clearDestination)
    {
        this.state=state;
#if MACCATALYST
        state.BundleFits=hud.CanOpenDesktopBundle;
#endif
        this.hud=hud;this.items=items;
        state.ClassResetAllowed=id=>classes.Find(id) is not null;
        hud.LuckyCharmSelectionRequested+=(id,reviewed)=>state.RequestLuckyCharmSelection(id,reviewed);hud.LuckyCharmClosed+=state.DismissLuckyCharm;
        hud.InventoryItemSelected+=item=>
        {
            if(items.Find(item.ItemId)?.Type!=47)return;
            if(state.QuestJournal is null)state.RequestJournal();
            if(state.QuestHistory is null)state.RequestQuestHistory();
        };
        hud.CanUseItem=item=>state.CanRequestUse(item) || state.CanChooseClassReset(item) || state.CanChooseTextItem(item) || state.CanChooseFrontItemUse(item);
        hud.ChooseFrontItemUse=state.ChooseFrontItemUse;hud.CanUseFrontItem=state.CanUseFrontItem;
        hud.FrontItemUseDismissed+=state.CancelFrontItemChoice;
        hud.FrontItemUseRequested+=choice=>
        {
            if(!state.RequestFrontItemUse(choice))hud.UpdateWorldMessage("Player or item changed. Choose again.");
            hud.StopControls();
        };
        hud.CanResetClass=(item,id)=>state.CanChooseClassReset(item) && id!=state.ConfirmedClassId && classes.Find(id) is not null;
        hud.ClassResetRequested+=(item,id)=>
        {
            clearDestination();
            if(!state.RequestClassReset(item,id))hud.UpdateWorldMessage("Item or class changed. Choose again when ready.");
            Update();
        };
        hud.TextItemRequested+=(item,text)=>
        {
            clearDestination();
            if(!state.RequestTextItem(item,text))hud.UpdateWorldMessage("Item changed or busy. Try again when ready.");
            Update();
        };
        hud.UseRequested+=item=>
        {
            clearDestination();
            if(!state.RequestUse(item))hud.UpdateWorldMessage("Cannot use this item right now.");
            Update();
        };
        hud.CanStyleEquipItem=state.CanRequestStyleEquip;hud.StyleEquipRequested+=item=>
        {
            state.RequestStyleEquip(item);
            Update();
        };
#if MACCATALYST
        hud.DesktopEquipToSlot=(item,slot)=>
        {
            var type=items.Find(item.ItemId)?.Type??0;
            clearDestination();
            var submitted=EquipmentRules.StyleSlot(type)==slot?state.RequestStyleEquip(item):state.RequestEquipOrdinary(item,slot);
            Update();return submitted;
        };
#endif
        hud.CanEquipItem=state.CanRequestEquip;
        hud.CanUnequipItem=state.CanRequestUnequip;
        hud.UnequipRequested+=(slot,item)=>
        {
            clearDestination();
            if(!state.RequestUnequip(slot,item))hud.UpdateWorldMessage("Cannot unequip this item right now.");
            Update();
        };
        hud.EquipRequested+=item=>
        {
            clearDestination();
            if(!state.RequestEquip(item))hud.UpdateWorldMessage("Cannot equip this item right now.");
            Update();
        };
        hud.SitRequested+=sitting=>
        {
            clearDestination();
            if(!state.RequestSit(sitting))hud.UpdateWorldMessage("Wait until the current action finishes.");
            Update();
        };
    }
    private bool classResetProfileRequested;
    private string? lastWaterStatus,lastFishingStatus;
    private WorldInventory? classifiedInventory;
    private bool inventoryClassified,hasClassResetItem;
    internal void Update()
    {
        if(!inventoryClassified || !ReferenceEquals(classifiedInventory,state.Inventory))
        {
            inventoryClassified=true;classifiedInventory=state.Inventory;hasClassResetItem=false;
            foreach(var entry in classifiedInventory?.Entries??[])
                if(entry.Amount>0 && items.Find(entry.ItemId) is {Type:8,EffectTarget:1}){hasClassResetItem=true;break;}
        }
        if(!classResetProfileRequested && state.ConfirmedClassId is null && state.Player is {} own
            && hasClassResetItem
            && state.RequestPaperdoll(own.Id))classResetProfileRequested=true;
#if MACCATALYST
        hud.UpdateLoadoutStatus(state.LoadoutStatus);
#endif
        hud.UpdateActionState(state.CanChangePosture,state.PosturePending,state.PostureStatus,state.EquipmentPending,state.EquipmentStatus);
        hud.UpdateItemUseState(state.ItemUsePending,state.ItemUseStatus);
        if(lastFishingStatus!=state.FishingStatus){lastFishingStatus=state.FishingStatus;if(lastFishingStatus is not null)hud.UpdateWorldMessage(lastFishingStatus);}
        if(lastWaterStatus!=state.WaterStatus){lastWaterStatus=state.WaterStatus;if(lastWaterStatus is not null)hud.UpdateWorldMessage(lastWaterStatus);}
    }
}

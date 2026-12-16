using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private bool PaperdollOpen=>
#if MACCATALYST
        desktopPaperdollOpen;
#else
        selected=="Paperdoll" && expanded;
#endif
    private WorldActor? PaperdollActor => inspectedActor ?? currentPlayer;
    private void RefreshPaperdoll()
    {
#if MACCATALYST
        characterDetails.OwnAttributes=inspectedActor is null?attributes:null;
#endif
        characterDetails.IsOwnPaperdoll=inspectedActor is null && currentPlayer is not null;
        characterDetails.Update(PaperdollActor,inspectedActor is null?currentEquipment:null,currentPaperdoll);
        if(inspectionDeadline!=default && DateTimeOffset.UtcNow>inspectionDeadline && currentPaperdoll is null)
            characterDetails.SetStatus("Could not load profile. Close and try again.");
    }
    public void UpdatePaperdoll(WorldPaperdoll? value)
    {
        if(ReferenceEquals(value,currentPaperdoll) || (value is not null && value.PlayerId!=PaperdollActor?.Id))return;
        currentPaperdoll=value;
        if(value is not null)inspectionDeadline=default;
        if(PaperdollOpen)RefreshPaperdoll();
    }
    public void UpdateEquipment(WorldEquipment? value){currentEquipment=value;if(PaperdollOpen)RefreshPaperdoll();}
    public void ShowPlayerOptions(WorldActor actor,double x,double y)
    {
        if(actor.Id==currentPlayer?.Id)return;
        StopControls();playerOptions.Show(actor,new CGPoint(World.Frame.X+x*World.Bounds.Width,World.Frame.Y+y*World.Bounds.Height));
        BringSubviewToFront(playerOptions);
    }
    public void DismissPlayerOptions()=>playerOptions.Hide();
    public void InspectPlayer(WorldActor actor)
    {
        playerOptions.Hide();StopControls();inspectedActor=actor.Id==currentPlayer?.Id?null:actor;
        currentPaperdoll=null;inspectionDeadline=DateTimeOffset.UtcNow.AddSeconds(8);
        ShowPaperdoll();PaperdollRequested?.Invoke(actor.Id);
    }
    public void ShowPaperdoll()
    {
#if MACCATALYST
        desktopPaperdollOpen=true;
        if(inspectedActor is null && DesktopInputSettings.Read(DesktopInputSettings.AutoInventoryKey)){selected="Bag";expanded=true;}
#else
        selected="Paperdoll";expanded=true;
#endif
        RefreshPanel();
    }
    private void ClosePaperdoll()
    {
#if MACCATALYST
        desktopPaperdollOpen=false;inspectedActor=null;inspectionDeadline=default;
        if(desktopPaperdollHover)ClearDesktopBagTip();
#else
        expanded=false;
#endif
        RefreshPanel();
    }
    public void ShowQuests(){selected="Quests";expanded=true;RefreshPanel();}
    public void ShowInventory() { selected="Bag";expanded=true;RefreshPanel(); }
    private void Select(string title)
    {
        playerOptions.Hide();
#if MACCATALYST
        if(title=="Map"){SetDesktopOverlay(!desktopOverlayOpen);return;}
        if(title=="Paperdoll" && PaperdollOpen && inspectedActor is null){ClosePaperdoll();return;}
#endif
        if(title=="Paperdoll" && (selected!="Paperdoll" || !expanded || inspectedActor is not null))
        {
            if(currentPlayer is {} own)InspectPlayer(own);
            return;
        }
        expanded=selected==title?!expanded:true;selected=title;RefreshPanel();
        if(title=="Skills" && expanded){StopControls();LoadSkillsIfMissing();}
        if(title=="Quests" && expanded)journal.RefreshSelected();
        if(title=="Map" && expanded){StopControls();MapOpened?.Invoke();}
    }
    private bool MapOverlayRequested=>
#if MACCATALYST
        desktopOverlayOpen;
#else
        expanded && selected=="Map";
#endif
    private void RefreshPanel()
    {
        if(ChatOpen)StopControls();
        if(selected!="Quests" || !expanded)journal.CancelChoices();
        if(!PaperdollOpen)characterDetails.CancelDrag();
        if(selected!="Bag" || !expanded || inventoryUnsupported)inventory.CancelDrag();
        if(selected!="Stats" || !expanded)stats.CancelTrainingSelection();
        if(!mapOverview.Hidden && !MapOverlayRequested && !mapOverview.FollowsPlayer && mapOverview.RequestedView is {} retained)
        {
            cameraPan.Retain(retained.Camera);
            zoom=WorldZoom.Magnification(retained);
            UpdateCameraDescription();
        }
        drawer.Hidden=!expanded || selected=="Map";
#if !MACCATALYST
        playersOverlayDismiss.Hidden=drawer.Hidden || selected!="Players";
        drawer.AccessibilityViewIsModal=!playersOverlayDismiss.Hidden;
        if(!playersOverlayDismiss.Hidden){BringSubviewToFront(playersOverlayDismiss);BringSubviewToFront(drawer);}
#endif
        mapOverview.Hidden=sceneLocked || !MapOverlayRequested;
        LayoutWorldMarkers();
        drawerClose.AccessibilityLabel=$"Close {(selected=="Bag"?"Inventory":selected)}";
        panelTitle.AttributedText=EoTypography.Title(selected=="Bag"?"Inventory":selected,18);
        panelMessage.Hidden=selected is "Paperdoll" or "Stats" or "Chat" or "Skills" or "Quests" or "Players";stats.Summary.Hidden=selected!="Stats";
        panelMessage.Text=selected switch{"Bag"=>inventoryUnsupported ? "Inventory unavailable · response not supported" : currentInventory is {} bag ? selectedItem??(bag.Entries.Count==0?"Your bag is empty.":inventory.VisibleItemCount==0?$"Tab {inventory.ActivePage+1} is empty.":"Select an item") : "Waiting for inventory…","Chat"=>"","Skills"=>"","Players"=>players.OnlineVisible?"Server-wide player list.":"Tap a nearby player to view their paperdoll.","Quests"=>journalStatus,_=>currentPlayer?.Name??"Character unavailable"};
        foreach(var button in NavigationButtons.Concat(new[]{paperdoll})){button.Selected=expanded&&button.AccessibilityIdentifier=="hud-"+selected.ToLowerInvariant();button.AccessibilityValue=button.Selected?"Open":"Closed";}
        RefreshMoreButton();RefreshStatPointAccessibility();
        journal.Hidden=selected!="Quests";
        characterDetails.Hidden=!PaperdollOpen;players.Hidden=selected!="Players";
        if(PaperdollOpen)
        {
#if !MACCATALYST
            panelMessage.Text=PaperdollActor?.Name??"Character unavailable";
#endif
            RefreshPaperdoll();
        }
#if MACCATALYST
        desktopPaperdoll.Hidden=!PaperdollOpen || sceneLocked;
        RefreshDesktopBagTip();
#endif
        RefreshInventoryPages();
        inventory.Hidden=weightLabel.Hidden=selected!="Bag";
        weightLabel.Text=currentInventory is {WeightConfirmed:true} contents?$"{contents.Weight} / {contents.Capacity}":"";
        skills.SetVisible(selected=="Skills" && expanded && !sceneLocked);
        chat.Hidden=selected!="Chat";
        if(selected!="Chat" || !expanded)DismissChatKeyboard();
        stats.Hidden=selected!="Stats";stats.Update(currentPlayer,currentInventory,experience?.Total,attributes);
        RefreshEquipmentAction();
        UpdateChatPresentation();
        SetNeedsLayout();
    }
#if MACCATALYST && DEBUG
    internal void MeasureInventoryStats()=>stats.MeasureInventoryQuantityProjection(currentPlayer,attributes);
#endif
    public void UpdateInventory(WorldInventory? bag,bool unsupported=false)
    {
        quantityView.UpdateInventory(bag,unsupported);
        if(inventoryUnsupported!=unsupported){inventoryUnsupported=unsupported;RefreshPanel();}
        if(ReferenceEquals(bag,currentInventory))return;
        currentInventory=bag;
#if MACCATALYST
        RefreshQuickCast();
#endif
        var retained=selectedDescriptor is {} descriptor?bag?.Entries.FirstOrDefault(entry=>entry.Descriptor==descriptor):null;
        if(retained is null){selectedItem=null;selectedDescriptor=null;}
        else selectedItem=(itemCatalog.Find(retained.ItemId)?.Cursed==true?"Cursed · ":"")+$"{itemCatalog.Find(retained.ItemId)?.Name??"Item"} · ×{retained.Amount:N0}";
        inventory.Update(bag?.Entries??[]);
        RefreshPanel();
    }
    public void UpdatePlayers(IEnumerable<WorldActor> actors)
    {
        var snapshot=actors.ToArray();
        nearbyActors=snapshot;players.Update(snapshot,currentPlayer?.Id);
        if(playerOptions.Target is {} target && !snapshot.Any(a=>a.Id==target.Id && string.Equals(a.Name,target.Name,StringComparison.Ordinal)))playerOptions.Hide();
    }
}

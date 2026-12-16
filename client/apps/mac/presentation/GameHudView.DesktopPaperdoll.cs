#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly UIView desktopPaperdoll=new(){Hidden=true,ClipsToBounds=true,AccessibilityIdentifier="desktop-paperdoll"};
    private readonly UILabel paperdollTitle=new(){Text="Paperdoll",Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(244,224,180),UserInteractionEnabled=true};
    private readonly UIButton paperdollClose=new HudButton{AccessibilityLabel="Close paperdoll"};
    private bool desktopPaperdollOpen;
    private CGPoint? paperdollOrigin;
    internal Func<ItemDescriptor,EquipmentSlot,bool>? DesktopEquipToSlot {get;set;}

    internal Func<int,bool>? RequestInspectedQuests
    {set=>characterDetails.RequestInspectedQuests=value;}
    internal void UpdateInspectedQuests(int target,InspectedCompletedQuests? history,bool pending,string? status)
        =>characterDetails.UpdateInspectedQuests(target,history,pending,status);

    private void SetupDesktopPaperdoll()
    {
        desktopPaperdoll.BackgroundColor=UIColor.FromRGB(57,45,31);
        desktopPaperdoll.Layer.BorderWidth=2;desktopPaperdoll.Layer.BorderColor=UIColor.FromRGB(150,120,77).CGColor;
        paperdollClose.SetTitle("×",UIControlState.Normal);paperdollClose.TouchUpInside+=(_,_)=>ClosePaperdoll();
        paperdollTitle.AddGestureRecognizer(new UIPanGestureRecognizer(g=>
        {
            ClearDesktopBagTip();
            var movement=g.TranslationInView(this);
            paperdollOrigin=new(desktopPaperdoll.Frame.X+movement.X,desktopPaperdoll.Frame.Y+movement.Y);
            g.SetTranslation(CGPoint.Empty,this);LayoutDesktopPaperdoll();
        }));
        desktopPaperdoll.AddSubviews(paperdollTitle,paperdollClose,characterDetails);
        InsertSubviewAbove(desktopPaperdoll,drawer);
    }
    private void LayoutDesktopPaperdoll()
    {
        if(desktopPaperdoll.Hidden)return;
        var world=World.Frame;
        var width=Math.Max(1,Math.Min(450,Math.Min(world.Width-12,(world.Height-90)*405/290)));
        var height=width*290/405+84;
        var x=Math.Clamp((double)(paperdollOrigin?.X??(world.GetMidX()-width/2)),0,Math.Max(0,Bounds.Width-width));
        var y=Math.Clamp((double)(paperdollOrigin?.Y??(world.GetMidY()-height/2)),0,Math.Max(0,Bounds.Height-height));
        desktopPaperdoll.Frame=new CGRect(x,y,width,height);
        paperdollTitle.Frame=new CGRect(10,0,width-48,32);paperdollClose.Frame=new CGRect(width-40,0,40,32);
        characterDetails.Frame=new CGRect(0,32,width,height-32);
    }
#if DEBUG
    internal void VerifyPaperdollBadges()
    {
        characterDetails.VerifyBadgePreview();
        CaptureDesktopPreview("eo-paperdoll-badges");
    }
    internal void VerifyPaperdollInspectedQuests(int player)
    {
        RequestInspectedQuests=id=>id==player;
        characterDetails.VerifyInspectedQuestPreview(player);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(200),
            _=>CaptureDesktopPreview("eo-paperdoll-inspected-quests"));
    }
    internal void VerifyPaperdollGuildCard()
    {
        characterDetails.VerifyGuildCardPreview();
        CaptureDesktopPreview("eo-paperdoll-guild-page");
    }
    internal void VerifyDesktopEquipDrop(ItemDescriptor ring)
    {
        if(currentPlayer is not {} self || Window is null)throw new InvalidOperationException("Offline player required.");
        ShowPaperdoll();LayoutIfNeeded();desktopPaperdoll.LayoutIfNeeded();characterDetails.LayoutIfNeeded();
        var point=characterDetails.PreviewRingPoint();
        int submits=0;
        var previous=DesktopEquipToSlot;
        DesktopEquipToSlot=(item,slot)=>{if(item!=ring || slot!=EquipmentSlot.Ring2)throw new InvalidOperationException("Wrong equipment target.");submits++;return true;};
        try
        {
            if(!DropOnDesktopPaperdoll(ring,point) || submits!=1 || drawer.Hidden || inventory.Hidden)
                throw new InvalidOperationException("Inventory drop did not reach the second ring slot.");
            inspectedActor=self with{Id=self.Id+1,Name="Preview visitor"};
            if(!DropOnDesktopPaperdoll(ring,point) || submits!=1)throw new InvalidOperationException("Remote paperdoll accepted an item.");
        }
        finally{DesktopEquipToSlot=previous;inspectedActor=null;RefreshPaperdoll();}
        Console.WriteLine("Desktop paperdoll exact slot and remote target checks passed.");
    }
#endif
    private bool DropOnDesktopPaperdoll(ItemDescriptor item,CGPoint windowPoint)
    {
        if(!PaperdollOpen || desktopPaperdoll.Hidden || Window is null ||
            !desktopPaperdoll.Bounds.Contains(desktopPaperdoll.ConvertPointFromView(windowPoint,Window)))return false;
        if(inspectedActor is not null || equipmentPending || inventoryUnsupported || currentInventory?.Entries.Any(e=>e.Descriptor==item && e.Amount>0)!=true)return true;
        var slot=characterDetails.SlotUnder(windowPoint);
        if(slot is {} target && EquipmentRules.CanFit(itemCatalog.Find(item.ItemId)?.Type??0,target) &&
            DesktopEquipToSlot?.Invoke(item,target)==true)return true;
        characterDetails.SetStatus("Drop the item on a compatible equipment slot.");return true;
    }
}

internal sealed partial class CharacterDetailsView
{
#if DEBUG
    internal CGPoint PreviewRingPoint()
    {
        var rect=Slots[Array.IndexOf(SlotOrder,EquipmentSlot.Ring2)];var scale=board.Bounds.Width/405;
        return board.ConvertPointToView(new CGPoint(rect.GetMidX()*scale,rect.GetMidY()*scale),Window);
    }
#endif
    internal Action? DesktopSlotsChanged {get;set;}
    internal Action? DesktopEquipmentDragBegan {get;set;}
    internal (int ItemId,int Amount,ItemDescriptor? Descriptor)? DesktopItemUnderPointer(CGPoint windowPoint)
    {
        if(draggedItem is not null || equipment is not {} equipped || SlotUnder(windowPoint) is not {} slot)return null;
        var id=equipped.ItemId(slot);
        return id>0?(id,1,equipped.Descriptor(slot)):null;
    }
    internal EquipmentSlot? SlotUnder(CGPoint windowPoint)
    {
        if(Window is null || showingGuildPage || showingInspectedQuests || showingProfile && profilePane?.Frame.Contains(board.ConvertPointFromView(windowPoint,Window))==true)return null;
        var point=board.ConvertPointFromView(windowPoint,Window);
        var scale=board.Bounds.Width/405;
        if(scale<=0)return null;
        var pixel=new CGPoint(point.X/scale,point.Y/scale);
        var slots=cosmetic?DesktopCosmetics:Slots;
        for(int i=0;i<slots.Length;i++)if(slots[i].Contains(pixel))return SlotAt(i);
        return null;
    }
}
#endif

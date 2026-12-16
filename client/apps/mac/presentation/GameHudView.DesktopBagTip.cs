#if MACCATALYST
using CoreGraphics;
using Endless.Apple.World;
using Foundation;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class InventoryGridView
{
    internal Action? DesktopDragBegan {get;set;}
    internal Action? DesktopBagLayoutChanged {get;set;}
    internal InventoryEntry? DesktopItemUnderPointer(CGPoint point,UIView source)
    {
        if(draggedItem is not null || laidOutWidth<0 || !Bounds.Contains(ConvertPointFromView(point,source)))return null;
        var local=board.ConvertPointFromView(point,source);
        var cell=board.Cell;
        var rowHeight=board.RowHeight;
        foreach(var placement in placements)
            if(ItemFrame(placement,cell,rowHeight).Contains(local))return entries[placement.Index];
        return null;
    }
#if DEBUG
    internal CGPoint DesktopItemPointer(int index,UIView target)=>board.ConvertPointToView(buttons[index].Center,target);
#endif
}

public sealed partial class GameHudView
{
    private readonly UIView desktopBagTip=new()
    {
        Hidden=true,UserInteractionEnabled=false,BackgroundColor=UIColor.FromRGBA(38,28,15,245),
        AccessibilityIdentifier="desktop-bag-tooltip"
    };
    private readonly UILabel desktopBagTipText=new()
    {Lines=0,TextAlignment=UITextAlignment.Center,TextColor=UIColor.FromRGB(245,225,178)};
    private readonly UIImageView desktopBagTipElement=new(){Hidden=true};
    private readonly UIImage?[] desktopElementArt=new UIImage?[8];
    private CGPoint? desktopBagPointer;
    private (int ItemId,int Amount,ItemDescriptor? Descriptor)? desktopBagTipItem;
    private bool desktopPaperdollHover;
    private CGSize desktopBagTipSize;
    private bool desktopBagTipExtended,desktopBagTipShowElements;

    private void SetupDesktopBagTip()
    {
        desktopBagTipText.Font=EoTypography.Body(13);
        desktopBagTipElement.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        desktopBagTip.AddSubviews(desktopBagTipText,desktopBagTipElement);
        desktopBagTip.Layer.BorderColor=UIColor.FromRGB(130,99,59).CGColor;
        desktopBagTip.Layer.BorderWidth=1;
        AddSubview(desktopBagTip);
        ApplyDesktopBagTipPreference();
        inventory.DesktopDragBegan=ClearDesktopBagTip;
        inventory.DesktopBagLayoutChanged=RefreshDesktopBagTip;
        inventory.Scrolled+=(_,_)=>RefreshDesktopBagTip();
        BindItemHover(inventory,false);
        BindItemHover(desktopPaperdoll,true);
        characterDetails.DesktopSlotsChanged=RefreshDesktopBagTip;
        characterDetails.DesktopEquipmentDragBegan=ClearDesktopBagTip;
    }

    private void BindItemHover(UIView view,bool paperdoll)
    {
        view.AddGestureRecognizer(new UIHoverGestureRecognizer(gesture=>
        {
            if(gesture.State is not (UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed))
            {
                if(desktopPaperdollHover==paperdoll)ClearDesktopBagTip();
                return;
            }
            desktopPaperdollHover=paperdoll;
            desktopBagPointer=gesture.LocationInView(this);
            RefreshDesktopBagTip();
        }));
    }

    private (int ItemId,int Amount,ItemDescriptor? Descriptor)? DesktopHoveredItem(CGPoint pointer)
    {
        if(sceneLocked || modals.AnyVisible)return null;
        if(desktopPaperdollHover)
        {
            if(!PaperdollOpen || desktopPaperdoll.Hidden || Window is not {} window ||
                !desktopPaperdoll.Bounds.Contains(desktopPaperdoll.ConvertPointFromView(pointer,this)))return null;
            return characterDetails.DesktopItemUnderPointer(ConvertPointToView(pointer,window));
        }
        if(!expanded || selected!="Bag" || inventoryUnsupported || inventory.Hidden)return null;
        // The floating paperdoll can overlap the bag.
        if(!desktopPaperdoll.Hidden && desktopPaperdoll.Bounds.Contains(desktopPaperdoll.ConvertPointFromView(pointer,this)))return null;
        return inventory.DesktopItemUnderPointer(pointer,this) is {} entry?(entry.ItemId,entry.Amount,entry.Descriptor):null;
    }

    private void ApplyDesktopBagTipPreference()
    {
        desktopBagTipExtended=DesktopInputSettings.Read(DesktopInputSettings.ExtendedItemTooltipsKey);
        desktopBagTipShowElements=DesktopInputSettings.Read(DesktopInputSettings.ElementalIconsKey);
        desktopBagTipItem=null;
        RefreshDesktopBagTip();
    }

    private void ClearDesktopBagTip()
    {
        desktopBagPointer=null;
        desktopBagTipItem=null;
        desktopBagTip.Hidden=true;
    }

    private void RefreshDesktopBagTip()
    {
        if(hudDisposed || desktopBagPointer is not {} pointer)return;
        if(DesktopHoveredItem(pointer) is not {} entry)
        {desktopBagTip.Hidden=true;return;}
        if(desktopBagTipItem!=entry)
        {
            var data=itemCatalog.Find(entry.ItemId);
            var title=ItemName(entry.ItemId);
            if(entry.Amount>1)title+=$" ×{entry.Amount:N0}";
            if(desktopBagTipExtended && data is not null)
            {
                title+=$"\nWeight {data.Weight}";
                if(data.Cursed)title+=" · Cursed";
                if(data.BaseStatsText.Length>0)title+="\n"+data.BaseStatsText;
            }
            desktopBagTipText.Text=title;
            var element=desktopBagTipExtended && desktopBagTipShowElements
                ? data is {Element:>0}?data.Element:entry.Descriptor?.ElementVariant??0
                : 0;
            desktopBagTipElement.Image=element>0?desktopElementArt[element]??=LoadDesktopElementArt(element):null;
            desktopBagTipElement.Hidden=desktopBagTipElement.Image is null;
            var iconWidth=desktopBagTipElement.Hidden?0:15;
            var measured=desktopBagTipText.SizeThatFits(new CGSize(Math.Max(1,Math.Min(290,Bounds.Width)-16-iconWidth),Bounds.Height));
            desktopBagTipSize=new CGSize(Math.Min(Bounds.Width,measured.Width+16+iconWidth),measured.Height+10);
            desktopBagTipText.Frame=new CGRect(8+iconWidth,5,desktopBagTipSize.Width-16-iconWidth,measured.Height);
            desktopBagTipElement.Frame=new CGRect(8,7,7,9);
            desktopBagTipItem=entry;
        }
        var size=desktopBagTipSize;
        desktopBagTip.Frame=new CGRect(Math.Clamp(pointer.X-size.Width/2,0,Math.Max(0,Bounds.Width-size.Width)),
            Math.Clamp(pointer.Y-size.Height-12,0,Math.Max(0,Bounds.Height-size.Height)),size.Width,size.Height);
        if(desktopBagTip.Hidden){BringSubviewToFront(desktopBagTip);desktopBagTip.Hidden=false;}
    }

    private UIImage LoadDesktopElementArt(int element)
    {
        // 446f38 crops 7 × 9 from GFX002/70. 448f70 installs the cyan key.
        var source=ClientAssets.For(desktopAssetRoot).Archive("gfx/gfx002.egf").Bitmap(70);
        const int width=7,height=9;
        var rgba=new byte[width*height*4];
        var x=120+8*element;
        for(var row=0;row<height;row++)
            Buffer.BlockCopy(source.Rgba,((38+row)*source.Width+x)*4,rgba,row*width*4,width*4);
        for(var index=0;index<rgba.Length;index+=4)
            if(rgba[index]==0 && rgba[index+1]==255 && rgba[index+2]==255)rgba[index+3]=0;
        using var png=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,rgba)));
        return UIImage.LoadFromData(png)!;
    }

    private void DisposeDesktopBagTip()
    {
        desktopBagTip.Dispose();desktopBagTipText.Dispose();desktopBagTipElement.Dispose();
        foreach(var art in desktopElementArt)art?.Dispose();
    }

#if DEBUG
    internal void VerifyDesktopBagTip()
    {
        var id=Enumerable.Range(1,itemCatalog.Count).First(i=>itemCatalog.Find(i) is {InventoryGraphic:>0,BaseStatsText.Length:>0,Element:>0});
        var item=new InventoryEntry(id,2)
        {
            Descriptor=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,4,1,1,1])
        };
        ShowInventory();UpdateInventory(new(20,70,[item]));LayoutIfNeeded();inventory.LayoutIfNeeded();
        desktopBagTipExtended=desktopBagTipShowElements=true;
        desktopBagPointer=inventory.DesktopItemPointer(0,this);
        RefreshDesktopBagTip();
        if(desktopBagTip.Hidden || !desktopBagTipText.Text!.Contains(itemCatalog.Find(id)!.BaseStatsText) ||
            !desktopBagTipText.Text.Contains($"Weight {itemCatalog.Find(id)!.Weight}") ||
            !desktopBagTipText.Text.Contains("×2") || desktopBagTip.UserInteractionEnabled || desktopBagTipElement.Hidden ||
            !ReferenceEquals(desktopBagTipElement.Image,desktopElementArt[itemCatalog.Find(id)!.Element]))
            throw new InvalidOperationException("Desktop tooltip did not show the published item element without capturing input.");
        UpdateInventory(new(20,70,[item with {Amount=3}]));
        if(!desktopBagTipText.Text.Contains("×3"))throw new InvalidOperationException("Tooltip retained an old stack quantity.");
        CaptureDesktopPreview("eo-desktop-bag-element-offline");
        var ordinary=Enumerable.Range(2,itemCatalog.Count-1).First(i=>itemCatalog.Find(i) is {InventoryGraphic:>0,Element:0,Type:10});
        var variant=new InventoryEntry(ordinary,1)
        {
            Descriptor=ItemDescriptor.Parse([..EoWire.Number(ordinary,2),1,1,1,1,6,1,1,1])
        };
        UpdateInventory(new(20,70,[variant]));LayoutIfNeeded();inventory.LayoutIfNeeded();
        desktopBagPointer=inventory.DesktopItemPointer(0,this);RefreshDesktopBagTip();
        if(desktopBagTip.Hidden || !ReferenceEquals(desktopBagTipElement.Image,desktopElementArt[1]) || desktopBagTipElement.Hidden)
            throw new InvalidOperationException("Desktop tooltip omitted the exact variant element.");
        CaptureDesktopPreview("eo-desktop-bag-variant-offline");
        desktopBagTipShowElements=false;desktopBagTipItem=null;RefreshDesktopBagTip();
        if(!desktopBagTipElement.Hidden)throw new InvalidOperationException("Disabled elemental icon remained visible.");
        desktopBagTipExtended=false;desktopBagTipItem=null;RefreshDesktopBagTip();
        if(desktopBagTip.Hidden || desktopBagTipText.Text!.Contains('\n'))throw new InvalidOperationException("Short tooltip included extra stats.");
        CaptureDesktopPreview("eo-desktop-bag-tip-offline");
        inventory.SelectPage(1);inventory.LayoutIfNeeded();
        if(!desktopBagTip.Hidden)throw new InvalidOperationException("A tooltip carried onto an empty page.");
        inventory.SelectPage(0);inventory.LayoutIfNeeded();
        if(desktopBagTip.Hidden)throw new InvalidOperationException("A stationary pointer did not see the restored page.");
        ClearDesktopBagTip();
        if(!desktopBagTip.Hidden)throw new InvalidOperationException("Desktop tooltip stayed visible after pointer exit.");
        ApplyDesktopBagTipPreference();
        VerifyDesktopEquippedTip();
        Console.WriteLine("PASS: desktop bag and equipment tooltips use current quantity, slot and element.");
    }

    private void VerifyDesktopEquippedTip()
    {
        var self=currentPlayer??throw new InvalidOperationException("Offline player required.");
        var window=Window??throw new InvalidOperationException("Offline window required.");
        var ring=Enumerable.Range(2,itemCatalog.Count-1).First(i=>itemCatalog.Find(i) is {InventoryGraphic:>0,Element:0} item && EquipmentRules.CanFit(item.Type,EquipmentSlot.Ring2));
        var descriptor=ItemDescriptor.Parse([..EoWire.Number(ring,2),1,1,1,1,7,1,1,1]);
        ItemDescriptor[] slots=Enumerable.Repeat(ItemDescriptor.Parse([1,1,1,1,1,1,1,1,1,1]),15).ToArray();
        slots[(int)EquipmentSlot.Ring2]=descriptor;
        var equipped=new WorldEquipment(0,new int[15],new int[8]){SlotDescriptors=slots};
        ShowPaperdoll();UpdateEquipment(equipped);
        LayoutIfNeeded();desktopPaperdoll.LayoutIfNeeded();characterDetails.LayoutIfNeeded();
        desktopPaperdollHover=true;
        desktopBagTipExtended=desktopBagTipShowElements=true;
        desktopBagPointer=ConvertPointFromView(characterDetails.PreviewRingPoint(),window);
        RefreshDesktopBagTip();
        if(desktopBagTip.Hidden || !desktopBagTipText.Text!.StartsWith(ItemName(ring),StringComparison.Ordinal) ||
            !ReferenceEquals(desktopBagTipElement.Image,desktopElementArt[2]))
            throw new InvalidOperationException("Paperdoll did not resolve the exact equipment slot and variant.");
        CaptureDesktopPreview("eo-desktop-equipment-tooltip-offline");
        UpdateEquipment(equipped with {SlotDescriptors=null});
        if(!desktopBagTip.Hidden)throw new InvalidOperationException("An emptied equipment slot retained its tooltip.");
        UpdateEquipment(equipped);
        inspectedActor=self with {Id=self.Id+1};
        RefreshPaperdoll();
        if(!desktopBagTip.Hidden)throw new InvalidOperationException("A remote paperdoll inherited the local item tooltip.");
        ClosePaperdoll();ClearDesktopBagTip();desktopPaperdollHover=false;ApplyDesktopBagTipPreference();
    }
#endif
}
#endif

#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class LockerView
{
    private DesktopExchangePlacement desktopPlacement=null!;
    private DesktopHudArt desktopStorageArt=null!;
    private UIImage? desktopFrame;
    internal Func<CGPoint,bool>? InventoryPassThrough {get;set;}
    internal Func<CGPoint,bool>? DesktopBagDrop {get;set;}
    private bool DesktopTransferAvailable=>!Hidden && physical && !pending &&
        locker is not null && withdrawing && !showingInformation;
    internal bool IsDesktopStoragePoint(CGPoint point)=>DesktopTransferAvailable && Window is {} window &&
        grid.Bounds.Contains(grid.ConvertPointFromView(point,window));

    private bool DropDesktopStoredStack(InventoryEntry entry,CGPoint point)
    {
        if(!DesktopTransferAvailable || DesktopBagDrop?.Invoke(point)!=true)return false;
        if(entry.Descriptor is {} item && canTransfer?.Invoke(item,isChest?entry.Amount:1,true)==true)
            TransferRequested?.Invoke(entry,true);
        return true;
    }

    public override UIView? HitTest(CGPoint point,UIEvent? uievent)
    {
        var hit=base.HitTest(point,uievent);
        return hit==this && DesktopTransferAvailable && InventoryPassThrough?.Invoke(point)==true?null:hit;
    }

#if DEBUG
    internal void PreviewDesktopStorageTake(InventoryEntry entry,CGPoint point)=>DropDesktopStoredStack(entry,point);
    internal CGPoint DesktopStorageCenter()
        =>grid.ConvertPointToView(new CGPoint(grid.Bounds.GetMidX(),grid.Bounds.GetMidY()),Window);
#endif

    private void ConfigureDesktopStorage(string root)
    {
        desktopStorageArt=new(root);
        desktopPlacement=isChest
            ?new(new CGRect(35,23,272,270),new CGPoint(10,8),new CGPoint(358,39))
            :new(new CGRect(49,13,374,290),new CGPoint(10,8),new CGPoint(256,19));
        desktopPlacement.AllowDragging(this,title);
        backdrop.Layer.MagnificationFilter=backdrop.Layer.MinificationFilter=CALayer.FilterNearest;
        grid.ConfigureDesktopStorage(isChest?1:5);
        foreach(var label in new[]{title,summary,selection,itemStats,status,informationText})
        {
            label.Font=EoTypography.Body(12);
            if(label!=informationText)label.Lines=1;
        }
        foreach(var control in new[]{stored,owned,special,close,transfer})
            control.TitleLabel!.Font=EoTypography.Body(12);
        informationWell.BackgroundColor=UIColor.Clear;
        informationWell.Layer.BorderWidth=0;
    }

    private void LayoutDesktopStorage()
    {
        if(Hidden)return;
        desktopPlacement.Apply(panel,Bounds);
        backdrop.Image=desktopFrame??=desktopStorageArt.CropCurrent(isChest?51:81,0,0,(int)panel.Bounds.Width,(int)panel.Bounds.Height);
        backdrop.Frame=panel.Bounds;
        var width=panel.Bounds.Width;
        var height=panel.Bounds.Height;
        title.Frame=isChest?new CGRect(16,0,118,18):new CGRect(20,9,150,26);
        summary.Frame=isChest?new CGRect(132,0,127,18):new CGRect(170,9,191,26);

        var content=isChest?new CGRect(17,26,232,185):new CGRect(48,48,295,185);
        grid.Frame=content;informationWell.Frame=content;
        var textHeight=informationText.SizeThatFits(new CGSize(content.Width-12,nfloat.MaxValue)).Height;
        informationText.Frame=new CGRect(6,4,content.Width-12,textHeight);
        informationWell.ContentSize=new CGSize(content.Width,textHeight+8);

        if(isChest)
        {
            stored.Frame=new CGRect(14,228,50,23);
            owned.Frame=new CGRect(66,228,66,23);
            special.Frame=new CGRect(134,228,56,23);
            transfer.Frame=new CGRect(192,228,66,23);
            close.Frame=new CGRect(190,251,68,17);
            selection.Frame=new CGRect(15,212,120,16);
            itemStats.Frame=new CGRect(136,212,122,16);
            status.Frame=new CGRect(15,251,170,17);
        }
        else
        {
            stored.Frame=new CGRect(8,48,38,22);
            owned.Frame=new CGRect(8,73,38,22);
            owned.TitleLabel!.AdjustsFontSizeToFitWidth=true;
            transfer.Frame=new CGRect(width-97,height-27,83,22);
            close.Frame=new CGRect(width-178,height-27,76,22);
            selection.Frame=new CGRect(14,height-27,174,22);
            itemStats.Frame=new CGRect(188,height-45,width-202,17);
            status.Frame=new CGRect(14,height-45,itemStats.Hidden?width-28:172,17);
        }
    }

    internal void DismissDesktopChoice()=>close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
}
#endif

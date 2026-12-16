#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class ShopView
{
    // Initial origin at 68613c, drag bounds at 68a520.
    private readonly DesktopExchangePlacement desktopPlacement=new(new CGRect(49,13,284,290),new CGPoint(10,8),new CGPoint(346,19));
    private static readonly int[] MenuIconColumns=[0,1,4];
    private readonly DesktopHudArt desktopArt;
    private readonly string desktopRoot;
    private readonly UIImage?[] desktopMenuIcons=new UIImage?[MenuIconColumns.Length];
    private UIImage? desktopFrame;

    private void ConfigureDesktop()
    {
        desktopPlacement.AllowDragging(this,title);
        panel.Layer.BorderWidth=0;
        frame.Layer.MinificationFilter=CALayer.FilterNearest;
        title.Font=EoTypography.Body(13);
        title.Lines=1;
        title.LineBreakMode=UILineBreakMode.TailTruncation;
        foreach(var well in new UIView[]{title,scroll})
        {
            well.BackgroundColor=UIColor.Clear;
            well.Layer.BorderWidth=0;
        }
        foreach(var label in new[]{balance,detail,quantity})label.Font=EoTypography.Body(12);
        closeWindow.Hidden=true;
    }

    private UIImage DesktopMenuIcon(int index)
        =>desktopMenuIcons[index]??=desktopArt.CropCurrent(24,31*MenuIconColumns[index],0,31,31);

    private void LayoutDesktop()
    {
        if(Hidden)return;
        frame.Image??=desktopFrame??=desktopArt.CropCurrent(52,0,0,284,290);
        desktopPlacement.Apply(panel,Bounds);
        frame.Frame=panel.Bounds;
        title.Frame=new CGRect(15,10,254,26);

        var reviewing=!confirm.Hidden;
        var showingDetail=reviewing || status is not null;
        var listBottom=reviewing?(quantity.Hidden?211:181):showingDetail?211:242;
        scroll.Frame=new CGRect(14,45,252,listBottom-45);
        double y=4;
        foreach(var (row,label,icon) in rows)
        {
            var labelHeight=label.SizeThatFits(new CGSize(176,nfloat.MaxValue)).Height;
            var height=Math.Max(37,labelHeight+6);
            row.Frame=new CGRect(3,y,233,height);
            label.Frame=new CGRect(59,0,172,height);
            icon.Frame=new CGRect(5,(height-31)/2,31,31);
            y+=height;
        }
        scroll.ContentSize=new CGSize(scroll.Bounds.Width,y);
        var offset=Math.Clamp(scroll.ContentOffset.Y,0,Math.Max(0,y-scroll.Bounds.Height));
        if(scroll.ContentOffset.Y!=offset)scroll.ContentOffset=new CGPoint(0,offset);

        detail.Hidden=!showingDetail;
        detail.Frame=new CGRect(20,reviewing && !quantity.Hidden?182:212,244,31);
        balance.Hidden=showingDetail;
        balance.Frame=new CGRect(20,243,244,15);
        minus.Frame=new CGRect(20,214,28,27);
        quantity.Frame=new CGRect(51,214,75,27);
        plus.Frame=new CGRect(129,214,28,27);
        if(!sellQuantity.Hidden)
        {
            sellQuantity.Frame=new CGRect(20,214,157,27);
            quantity.Frame=new CGRect(183,214,81,27);
        }
        back.Frame=new CGRect(reviewing?20:96,256,92,24);
        confirm.Frame=new CGRect(172,256,92,24);
    }

    internal void DismissDesktopChoice()=>back.SendActionForControlEvents(UIControlEvent.TouchUpInside);

    internal int? DesktopCraftGender {get;set;}

    private void ReviewDesktopRecipe(int index)
    {
        if(shop is not {} offer || index>=offer.Recipes.Count || Window?.RootViewController is not {} host ||
            host.PresentedViewController is not null)return;
        var recipe=offer.Recipes[index];
        var gender=catalog.Find(recipe.ItemId)?.CraftGender;
        var warn=DesktopInputSettings.Read(DesktopInputSettings.CraftWarningsKey) &&
            gender is 0 or 1 && DesktopCraftGender is 0 or 1 && gender!=DesktopCraftGender;
        var workbench=new DesktopCraftRecipe(desktopRoot,recipe,inventory,Name,icons.Get,warn?gender:null,
            ()=>!Hidden && !pending && ReferenceEquals(shop,offer) && CanCraft(index),
            ()=>{if(!Hidden && ReferenceEquals(shop,offer))Craft(index);})
        {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        host.PresentViewController(workbench,false,null);
    }

#if DEBUG
    internal void PreviewDesktopCraft()
    {
        page=ShopPage.Recipes;
        SelectRecipe(0);
    }
#endif

    private void DisposeDesktop()
    {
        desktopFrame?.Dispose();
        foreach(var icon in desktopMenuIcons)icon?.Dispose();
    }
}
#endif

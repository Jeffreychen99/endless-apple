#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class TradeView
{
    // Initial origin at 67d6a4, drag bounds at 67ebc0.
    private readonly DesktopExchangePlacement desktopPlacement=new(new CGRect(49,13,550,290),new CGPoint(10,8),new CGPoint(80,19));
    private static readonly CGRect DesktopTradePrompt=new(185,44,270,160);
    private readonly DesktopHudArt desktopArt;
    private readonly UILabel ownStage=Label(12),partnerStage=Label(12);
    private UIImage? desktopTradeFrame;
    internal Func<CGPoint,bool>? InventoryPassThrough {get;set;}

    private bool CanDropOffer=>!Hidden && trade is {Active:true,OwnAgreement:0} && !pending && !unconfirmed && !choosing && !reviewing;
    internal bool IsDesktopOwnOfferPoint(CGPoint point)=>CanDropOffer && Window is {} window &&
        ownList.Bounds.Contains(ownList.ConvertPointFromView(point,window));

    public override UIView? HitTest(CGPoint point,UIEvent? uievent)
    {
        var hit=base.HitTest(point,uievent);
        return hit==this && CanDropOffer && InventoryPassThrough?.Invoke(point)==true?null:hit;
    }

#if DEBUG
    internal CGPoint DesktopOfferCenter(bool own)
    {
        var well=own?ownList:partnerList;
        return well.ConvertPointToView(new CGPoint(well.Bounds.GetMidX(),well.Bounds.GetMidY()),Window);
    }
#endif

    private void ConfigureDesktopTrade()
    {
        backdrop.Layer.MagnificationFilter=backdrop.Layer.MinificationFilter=CALayer.FilterNearest;
        foreach(var list in new[]{ownList,partnerList})
        {
            list.BackgroundColor=UIColor.Clear;
            list.Layer.BorderWidth=0;
        }
        foreach(var label in new[]{ownTitle,partnerTitle,ownStage,partnerStage})
        {
            label.Font=EoTypography.Body(13);
            label.Lines=1;
            label.LineBreakMode=UILineBreakMode.TailTruncation;
        }
        desktopPlacement.AllowDragging(this,ownTitle);
        desktopPlacement.AllowDragging(this,partnerTitle);
        ownStage.TextAlignment=partnerStage.TextAlignment=UITextAlignment.Center;
        status.Font=EoTypography.Body(12);
        foreach(var control in new[]{add,remove,cancel,agree})control.TitleLabel!.Font=EoTypography.Body(13);
        panel.AddSubviews(ownStage,partnerStage);
    }

    private void LayoutDesktopTrade()
    {
        if(Hidden)return;
        var active=trade?.Active==true;
        desktopPlacement.Apply(panel,Bounds,active?null:DesktopTradePrompt);

        backdrop.Frame=panel.Bounds;
        backdrop.Image=active?(desktopTradeFrame??=desktopArt.CropCurrent(50,0,0,550,290)):wood;
        title.Hidden=active && !choosing;
        title.Frame=new CGRect(16,10,panel.Bounds.Width-32,26);
        ownStage.Hidden=partnerStage.Hidden=!active || choosing;
        ownTitle.Frame=new CGRect(15,10,163,25);
        partnerTitle.Frame=new CGRect(282,10,163,25);
        ownStage.Frame=new CGRect(188,10,80,25);
        partnerStage.Frame=new CGRect(455,10,80,25);

        ownList.Frame=new CGRect(11,41,256,202);
        partnerList.Frame=new CGRect(278,41,256,202);
        LayoutDesktopOffer(ownList,trade?.OwnOffer?.Items.Count??0);
        LayoutDesktopOffer(partnerList,trade?.PartnerOffer?.Items.Count??0);
        bag.Frame=new CGRect(13,44,521,197);
        status.Frame=active?new CGRect(14,243,521,16):new CGRect(16,43,238,64);
        add.Frame=new CGRect(13,260,110,23);
        remove.Frame=new CGRect(132,260,100,23);
        cancel.Frame=active?new CGRect(240,260,105,23):new CGRect(16,121,111,26);
        agree.Frame=active?new CGRect(357,260,171,23):new CGRect(143,121,111,26);
    }

    internal void DismissDesktopChoice()=>cancel.SendActionForControlEvents(UIControlEvent.TouchUpInside);

    private static void LayoutDesktopOffer(UIScrollView list,int count)
    {
        const int pitch=37;
        const int width=237;
        foreach(var row in list.Subviews)
        {
            if(row is HudButton button)
            {
                button.Frame=new CGRect(0,6+(int)button.Tag*pitch,width,pitch);
                button.ViewWithTag(51)!.Frame=new CGRect(47,0,width-49,pitch);
                button.ViewWithTag(50)!.Frame=new CGRect(5,3,31,31);
            }
            else if(row is UILabel {Tag:-1} empty)
                empty.Frame=new CGRect(8,6,width-8,pitch);
        }
        list.ContentSize=new CGSize(list.Bounds.Width,6+Math.Max(1,count)*pitch);
    }
}
#endif

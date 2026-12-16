#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class TransportView
{
    private readonly string desktopRoot;
    private readonly DesktopExchangePlacement desktopPlacement=new(new CGRect(49,15,284,290),new CGPoint(10,8),new CGPoint(346,19));
    private readonly Dictionary<int,UIImage?> desktopBanners=[];
    private UIImage? desktopFrame;
    private const int DestinationPitch=64;

    private void ConfigureDesktopTransport()
    {
        desktopPlacement.AllowDragging(this,title);
        backdrop.Layer.MagnificationFilter=backdrop.Layer.MinificationFilter=CALayer.FilterNearest;
        title.Font=EoTypography.Body(13);title.Lines=1;
        detail.Font=EoTypography.Body(12);
        close.TitleLabel!.Font=EoTypography.Body(13);
        destinations.BackgroundColor=UIColor.Clear;
        confirm.Hidden=true;
    }

    private void ConfigureDesktopDestination(HudButton row,WorldTransportOption option,string price)
    {
        var caption=Label();caption.Font=EoTypography.Body(13);caption.Lines=1;
        caption.Frame=new CGRect(9,2,213,20);caption.Text=option.Name;
        var fare=Label();fare.Font=EoTypography.Body(11);fare.Lines=1;
        fare.Frame=new CGRect(9,46,213,16);fare.Text=price;fare.TextAlignment=UITextAlignment.Right;
        row.AccessibilityLabel=option.Name+" · "+price;
        if(option.BannerId is >0 and <=64008)
        {
            if(!desktopBanners.TryGetValue(option.BannerId,out var artwork))
            {
                var image=ClientAssets.For(desktopRoot).Archive("gfx/gfx032.egf").OptionalBitmap(option.BannerId);
                artwork=image is null?null:NativeWorldImage.CreateTransparent(image);
                if(artwork is not null)desktopBanners.Add(option.BannerId,artwork);
            }
            if(artwork is not null)
            {
                var banner=new UIImageView(artwork){Frame=new CGRect(39,21,180,27),ContentMode=UIViewContentMode.ScaleAspectFit};
                banner.Layer.MagnificationFilter=banner.Layer.MinificationFilter=CALayer.FilterNearest;
                row.AddSubview(banner);
            }
        }
        row.AddSubviews(caption,fare);
    }

    private void ReviewDesktopDestination()
    {
        var index=selected;
        if(listing is not {} offer || Window?.RootViewController is not {} host ||
            host.PresentedViewController is not null || !offer.CanSelect(index,inventory))
        {
            SetNeedsLayout();
            return;
        }
        var choice=offer.Options[index];
        var cost=choice.Cost==0?"No fare.":$"Fare {choice.Cost:N0} {offer.Payment!.Name}.";
        new DesktopConfirmation(null,choice.Name,cost,"Travel",()=>
        {
            if(!Hidden && !pending && ReferenceEquals(listing,offer) && offer.CanSelect(index,inventory))
                TravelRequested?.Invoke(offer,index);
        },()=>{}).Open(host);
    }

    private void LayoutDesktopTransport()
    {
        if(Hidden)return;
        desktopPlacement.Apply(panel,Bounds);
        backdrop.Image=desktopFrame??=new DesktopHudArt(desktopRoot).CropCurrent(52,0,0,284,290);
        backdrop.Frame=panel.Bounds;
        title.Frame=new CGRect(20,10,242,26);
        var showDetail=status is not null || selected>=0 && !confirm.Enabled;
        detail.Hidden=!showDetail;
        detail.Frame=new CGRect(21,207,229,34);
        destinations.Frame=new CGRect(15,46,251,showDetail?160:195);
        for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(0,3+i*DestinationPitch,234,DestinationPitch);
        destinations.ContentSize=new CGSize(destinations.Bounds.Width,rows.Count*DestinationPitch+3);
        var offset=Math.Clamp(destinations.ContentOffset.Y,0,Math.Max(0,destinations.ContentSize.Height-destinations.Bounds.Height));
        if(destinations.ContentOffset.Y!=offset)destinations.ContentOffset=new CGPoint(0,offset);
        close.Frame=new CGRect(92,253,90,26);
    }

    internal void DismissDesktopChoice()=>close.SendActionForControlEvents(UIControlEvent.TouchUpInside);

#if DEBUG
    internal void PreviewDesktopDestination()
    {
        if(rows.Count==0 || rows[0].Subviews.OfType<UIImageView>().FirstOrDefault()?.Image is null)
            throw new InvalidOperationException("The original destination banner did not load.");
        rows[0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }
#endif
}
#endif

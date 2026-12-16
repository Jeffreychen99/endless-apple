using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class ItemDocumentView:UIView
{
    private readonly UIView panel=new(),well=new(){BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly UIImageView woodView,image=new(){UserInteractionEnabled=false};
    private readonly UIScrollView scroll=new(){MaximumZoomScale=4,BouncesZoom=false};
    private readonly UILabel title=new(){Font=EoTypography.Body(18),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UIButton close=new HudButton();
    private UIImage? page;
    private bool resetZoom;
    public ItemDocumentView(UIImage wood,UIImage button)
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="item-document";
        woodView=new(wood);
        WoodPanelStyle.Apply(panel);well.Layer.BorderColor=UIColor.Black.CGColor;well.Layer.BorderWidth=1;
        AddSubview(panel);panel.AddSubviews(woodView,title,well,close);well.AddSubview(scroll);scroll.AddSubview(image);
        image.Layer.MagnificationFilter=image.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;image.AccessibilityIdentifier="item-document-page";
        scroll.ViewForZoomingInScrollView=_=>image;scroll.DidZoom+=(_,_)=>CenterPage();scroll.AccessibilityIdentifier="item-document-scroll";
        close.SetBackgroundImage(button,UIControlState.Normal);close.SetTitle("Close",UIControlState.Normal);EoTypography.StyleAction(close,17);close.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
        close.AccessibilityIdentifier="item-document-close";close.TouchUpInside+=(_,_)=>Hide();
    }
    public void Show(string name,UIImage artwork)
    {Hide();page=artwork;title.Text=name;image.Image=page;image.AccessibilityLabel=name;Hidden=false;resetZoom=true;SetNeedsLayout();}
    private void CenterPage()=>image.Center=new CGPoint(Math.Max(scroll.Bounds.Width,scroll.ContentSize.Width)/2,Math.Max(scroll.Bounds.Height,scroll.ContentSize.Height)/2);
    public void Hide(){Hidden=true;image.Image=null;page?.Dispose();page=null;}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(page is null)return;
        var w=Math.Min(430,Bounds.Width-28);var scale=Math.Min(1,(w-32)/page.Size.Width);
        var h=Math.Min(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-28,Math.Max(300,page.Size.Height*scale+132));
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);woodView.Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,44);well.Frame=new CGRect(14,60,w-28,h-128);scroll.Frame=well.Bounds.Inset(2,2);close.Frame=new CGRect((w-130)/2,h-56,130,44);
        if(resetZoom){scroll.ZoomScale=1;image.Frame=new CGRect(CGPoint.Empty,page.Size);scroll.ContentSize=page.Size;scroll.MinimumZoomScale=(nfloat)scale;scroll.ZoomScale=(nfloat)scale;scroll.ContentOffset=CGPoint.Empty;resetZoom=false;CenterPage();}
    }
    protected override void Dispose(bool disposing){if(disposing){Hide();}base.Dispose(disposing);}
}

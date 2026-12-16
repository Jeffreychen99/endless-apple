using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Read-only server information. Closing it never sends a game request.</summary>
internal sealed class ServerInformationView:UIView
{
    private readonly UIView panel=new(),well=new(){BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly UIImageView background;
    private readonly UILabel heading=new(){Font=EoTypography.Body(19),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UILabel text=new(){Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private readonly UIImageView illustration=new(){ContentMode=UIViewContentMode.ScaleAspectFit,Hidden=true};
    private readonly UIScrollView scroll=new(){AlwaysBounceVertical=false};
    private readonly UIButton close=new HudButton(),more=new HudButton();
    private Action? moreAction;
    public ServerInformationView(UIImage wood,UIImage button)
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="server-information";
        background=new(wood);panel.BackgroundColor=UIColor.FromRGB(143,105,44);panel.ClipsToBounds=true;
        WoodPanelStyle.Apply(panel);
        well.Layer.BorderWidth=1;well.Layer.BorderColor=UIColor.Black.CGColor;
        AddSubview(panel);panel.AddSubviews(background,heading,well,close,more);well.AddSubview(scroll);scroll.AddSubview(text);scroll.AddSubview(illustration);
        illustration.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        heading.AccessibilityIdentifier="server-information-title";text.AccessibilityIdentifier="server-information-text";
        scroll.AccessibilityIdentifier="server-information-scroll";
        close.SetBackgroundImage(button,UIControlState.Normal);close.SetTitle("Close",UIControlState.Normal);
        EoTypography.StyleAction(close,17);close.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
        more.SetBackgroundImage(button,UIControlState.Normal);more.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);EoTypography.StyleAction(more,17);
        more.Hidden=true;more.AccessibilityIdentifier="server-information-more";more.TouchUpInside+=(_,_)=>moreAction?.Invoke();
        close.AccessibilityIdentifier="server-information-close";close.TouchUpInside+=(_,_)=>Hide();
    }
    public void Show(string title,string message,string? moreLabel=null,Action? action=null,UIImage? image=null)
    {illustration.Image=image;illustration.Hidden=image is null;moreAction=action;more.Hidden=action is null;more.SetTitle(moreLabel,UIControlState.Normal);heading.Text=title;heading.AccessibilityLabel=title;text.Text=message;scroll.ContentOffset=CGPoint.Empty;Hidden=false;SetNeedsLayout();}
    public void Hide(){illustration.Image=null;illustration.Hidden=true;moreAction=null;more.Hidden=true;Hidden=true;text.Text=null;heading.Text=null;}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Hidden)return;
        var w=Math.Max(120,Math.Min(430,Bounds.Width-28));
        var textHeight=text.SizeThatFits(new CGSize(w-60,nfloat.MaxValue)).Height;
        var size=illustration.Image?.Size??CGSize.Empty;
        var scale=size.Width>0 && size.Height>0?Math.Min(1,Math.Min((w-60)/size.Width,100/size.Height)):0;
        var imageHeight=size.Height*scale;
        var inset=imageHeight>0?imageHeight+8:0;
        var h=Math.Min(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24,Math.Max(238,textHeight+154+inset));
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);
        background.Frame=panel.Bounds;heading.Frame=new CGRect(18,12,w-36,48);
        well.Frame=new CGRect(14,65,w-28,h-130);scroll.Frame=well.Bounds.Inset(2,2);
        illustration.Frame=new CGRect((scroll.Bounds.Width-size.Width*scale)/2,10,size.Width*scale,imageHeight);
        text.Frame=new CGRect(12,10+inset,w-56,textHeight);scroll.ContentSize=new CGSize(scroll.Bounds.Width,textHeight+20+inset);
        close.Frame=more.Hidden?new CGRect((w-130)/2,h-56,130,44):new CGRect(w/2+6,h-56,w/2-20,44);
        more.Frame=new CGRect(14,h-56,w/2-20,44);
    }
}

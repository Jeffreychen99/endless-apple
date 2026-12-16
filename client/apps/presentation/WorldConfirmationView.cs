using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Reusable wood dialog for a single explicit world decision.</summary>
internal sealed class WorldConfirmationView:UIView
{
    private readonly UIView panel=new();
    private readonly UIImageView background;
    private readonly UILabel title=new(){Font=EoTypography.Body(19),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UILabel message=new(){Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private readonly UIScrollView well=new(){BackgroundColor=UIColor.FromRGB(49,38,22),AlwaysBounceVertical=true};
    private readonly UIButton cancel=new HudButton(),confirm=new HudButton();
    private Action? accept,dismiss;
    public WorldConfirmationView(UIImage wood,UIImage button,string id="world-confirmation")
    {
        PanelOutsideDismiss.Install(this,cancel);
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier=id;
        background=new(wood);
        // The source frame has transparent edge pixels; underlying drawer text
        // must not show through a decision modal. The original grain stays on top.
        panel.BackgroundColor=UIColor.FromRGB(143,105,44);panel.ClipsToBounds=true;
        WoodPanelStyle.Apply(panel);
        well.Layer.BorderWidth=2;well.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        AddSubview(panel);panel.AddSubviews(background,title,well,cancel,confirm);well.AddSubview(message);
        message.AccessibilityIdentifier=id+"-text";
        foreach(var b in new[]{cancel,confirm})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);EoTypography.StyleAction(b,17);}
        cancel.SetTitle("Cancel",UIControlState.Normal);cancel.AccessibilityIdentifier=id+"-cancel";
        confirm.AccessibilityIdentifier=id+"-accept";
        cancel.TouchUpInside+=(_,_)=>{var callback=dismiss;Hide();callback?.Invoke();};
        confirm.TouchUpInside+=(_,_)=>{var callback=accept;Hide();callback?.Invoke();};
    }
    public void Show(string heading,string text,string action,Action accepted,Action dismissed)
    {title.Text=heading;message.Text=text;confirm.SetTitle(action,UIControlState.Normal);accept=accepted;dismiss=dismissed;well.ContentOffset=CGPoint.Empty;Hidden=false;SetNeedsLayout();}
    public void Hide(){Hidden=true;accept=dismiss=null;}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Math.Min(430,Bounds.Width-28);
        var textHeight=message.SizeThatFits(new CGSize(w-56,nfloat.MaxValue)).Height;
        var h=Math.Min(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24,Math.Max(238,textHeight+150));
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);
        background.Frame=panel.Bounds;title.Frame=new CGRect(18,14,w-36,48);
        well.Frame=new CGRect(14,65,w-28,h-134);message.Frame=new CGRect(14,10,w-56,textHeight);well.ContentSize=new CGSize(w-28,textHeight+20);
        var half=(w-42)/2;cancel.Frame=new CGRect(14,h-58,half,44);confirm.Frame=new CGRect(w/2+7,h-58,half,44);
    }
}

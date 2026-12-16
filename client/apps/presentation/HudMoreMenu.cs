using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed record HudMenuAction(string Id,string Title,Action? Selected,string? Detail=null,bool KeepOpen=false);

/// <summary>Occasional tools share one local modal; opening it never sends a game request.</summary>
internal sealed class HudMoreMenu:UIView
{
    private readonly UIView panel=new(){ClipsToBounds=true};
    private readonly UIControl dismiss=new();
    private readonly UIImageView wood;
    private readonly UILabel title=new(){Text="More",Font=EoTypography.Body(22),TextColor=UIColor.FromRGB(255,244,200)};
    private readonly UIButton close=new HudButton();
    private readonly UIScrollView list=new(){AlwaysBounceVertical=false};
    private readonly List<(UIButton Button,UILabel? Detail)> rows=[];
    public event Action? Closed;
    internal Action? UpdateActions;
    private Foundation.NSTimer? actionTimer;
    private void StopActionTimer(){actionTimer?.Invalidate();actionTimer?.Dispose();actionTimer=null;}
    public HudMoreMenu(UIImage background,UIImage button,UIImage control,IReadOnlyList<HudMenuAction> actions)
    {
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="hud-more-menu";
        wood=new(background){UserInteractionEnabled=false};
        WoodPanelStyle.Apply(panel);
        AddSubviews(dismiss,panel);panel.AddSubviews(wood,title,list,close);
        dismiss.TouchUpInside+=(_,_)=>Hide();
        close.SetBackgroundImage(control,UIControlState.Normal);close.SetTitle("×",UIControlState.Normal);
        close.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);close.TitleLabel!.Font=EoTypography.Body(22);
        close.AccessibilityLabel="Close More";close.AccessibilityIdentifier="hud-more-close";close.TouchUpInside+=(_,_)=>Hide();
        foreach(var action in actions)
        {
            var row=new HudButton(){Enabled=action.Selected is not null,AccessibilityIdentifier=action.Id};
            row.SetBackgroundImage(button,UIControlState.Normal);row.SetBackgroundImage(button,UIControlState.Disabled);
            row.SetTitle(action.Title,UIControlState.Normal);row.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            row.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);EoTypography.StyleAction(row,17);
            row.AccessibilityHint=action.Detail;
            row.TouchUpInside+=(_,_)=>{if(!action.KeepOpen)Hide();action.Selected?.Invoke();};
            UILabel? detail=action.Detail is {} text?new(){Text=text,Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(73,48,22),TextAlignment=UITextAlignment.Center}:null;
            list.AddSubview(row);if(detail is not null)list.AddSubview(detail);rows.Add((row,detail));
        }
    }
    internal UIButton? ActionButton(string id)=>rows.FirstOrDefault(row=>row.Button.AccessibilityIdentifier==id).Button;
    public void Show()
    {
        list.ContentOffset=CGPoint.Empty;Hidden=false;UpdateActions?.Invoke();SetNeedsLayout();
        StopActionTimer();actionTimer=Foundation.NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromMilliseconds(100),_=>UpdateActions?.Invoke());
        Foundation.NSRunLoop.Main.AddTimer(actionTimer,Foundation.NSRunLoopMode.Common);
    }
    public void Hide(){StopActionTimer();if(Hidden)return;Hidden=true;Closed?.Invoke();}
    protected override void Dispose(bool disposing){if(disposing)StopActionTimer();base.Dispose(disposing);}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Hidden)return;dismiss.Frame=Bounds;
        var width=Math.Min(340,Bounds.Width-28);var available=Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24;
        var contentHeight=rows.Sum(row=>row.Detail is null?54:78);var height=Math.Min(available,contentHeight+76);
        panel.Frame=new CGRect((Bounds.Width-width)/2,SafeAreaInsets.Top+12+(available-height)/2,width,height);wood.Frame=panel.Bounds;
        title.Frame=new CGRect(18,15,width-88,30);close.Frame=new CGRect(width-56,12,44,44);
        list.Frame=new CGRect(14,60,width-28,height-74);var y=0;
        foreach(var row in rows)
        {
            row.Button.Frame=new CGRect(0,y,list.Bounds.Width,46);
            if(row.Detail is {} detail)detail.Frame=new CGRect(0,y+48,list.Bounds.Width,22);
            y+=row.Detail is null?54:78;
        }
        list.ContentSize=new CGSize(list.Bounds.Width,contentHeight);
    }
}

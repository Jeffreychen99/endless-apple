using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

/// <summary>A deliberate named actor choice and review, using the existing HUD artwork.</summary>
internal sealed class SkillTargetView<T>:UIView where T:class
{
    private readonly UIView panel=new(),well=new(){BackgroundColor=UIColor.FromRGB(102,75,36)};
    private readonly UIScrollView list=new(){BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly UILabel title=new(){Font=EoTypography.Body(19),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UILabel review=new(){Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private readonly UIButton back=new HudButton(),cast=new HudButton();
    private readonly UIImage wood,button;
    private readonly List<(UIButton Button,T Target)> rows=[];
    private Func<T,bool>? allowed;
    private T? selected;
    private readonly string prefix,audience;
    private readonly Func<T,string> identity;
    private readonly Func<T,string> name,optionLabel;
    private int skillId;
    private string skillName="";
    private bool reviewRequired=true;
    public event Action<int,T>? Requested;
    public event Action? VisibilityChanged;
    public event Action<T?>? SelectionChanged;
    private CGRect presentationArea;
    public CGRect PresentationArea {get=>presentationArea;set{if(presentationArea==value)return;presentationArea=value;SetNeedsLayout();}}
#if DEBUG
    private int layoutPasses,selectionNotifications;
    internal void VerifyStableRefresh()
    {
        if(Hidden || selected is null)throw new InvalidOperationException("Target review required.");
        LayoutIfNeeded();var before=layoutPasses;var events=selectionNotifications;
        for(var i=0;i<100;i++)Update(true);
        LayoutIfNeeded();
        if(layoutPasses!=before || selectionNotifications!=events)throw new InvalidOperationException("Unchanged target review repeated layout or selection notifications.");
        AccessibilityValue="100 unchanged target updates: no layout or selection events";
    }
#endif
    private T? publishedSelection;
    private void PublishSelection(T? value)
    {if(EqualityComparer<T?>.Default.Equals(publishedSelection,value))return;publishedSelection=value;
#if DEBUG
        selectionNotifications++;
#endif
        SelectionChanged?.Invoke(value);}
    public SkillTargetView(string root,string prefix,string audience,Func<T,string> identity,Func<T,string> name,Func<T,string>? optionLabel=null)
    {
        PanelOutsideDismiss.Install(this,back);
        this.prefix=prefix;this.audience=audience;this.identity=identity;this.name=name;this.optionLabel=optionLabel??name;
        Hidden=true;AccessibilityIdentifier=$"{prefix}-target";AccessibilityViewIsModal=true;
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        // Match the shared confirmation underlay: transparent source-frame
        // pixels must not expose Skills text beneath a named Cast decision.
        panel.BackgroundColor=UIColor.FromRGB(143,105,44);panel.ClipsToBounds=true;
        WoodPanelStyle.Apply(panel);
        list.Layer.BorderWidth=well.Layer.BorderWidth=2;list.Layer.BorderColor=well.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        AddSubview(panel);panel.AddSubview(new UIImageView(wood));panel.AddSubviews(title,list,well,back,cast);well.AddSubview(review);
        review.AccessibilityIdentifier=$"{prefix}-review";
        foreach(var b in new[]{back,cast})Style(b);
        back.AccessibilityIdentifier=$"{prefix}-cancel";cast.AccessibilityIdentifier=$"{prefix}-cast";
        back.TouchUpInside+=(_,_)=>{if(selected is not null){selected=null;Refresh();}else Hide();};
        cast.SetTitle("Cast",UIControlState.Normal);
        cast.TouchUpInside+=(_,_)=>{if(selected is {} target && allowed?.Invoke(target)==true){var id=skillId;Hide();Requested?.Invoke(id,target);}};
    }
    private void Style(UIButton b)
    {b.SetBackgroundImage(button,UIControlState.Normal);
        if(b is HudButton{IsTextAction:false})b.TitleLabel!.Font=EoTypography.Body(17);
        else EoTypography.StyleAction(b,17);
        b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);}
    public void Show(int id,string skill,IReadOnlyList<T> targets,Func<T,bool> canUse,bool reviewRequired=true)
    {
        foreach(var row in rows){row.Button.RemoveFromSuperview();row.Button.Dispose();}rows.Clear();
        skillId=id;skillName=skill;allowed=canUse;selected=null;this.reviewRequired=reviewRequired;
        foreach(var target in targets)
        {
            var b=new HudButton{IsTextAction=false,AccessibilityIdentifier=$"{prefix}-option-{identity(target)}"};Style(b);b.SetTitle(optionLabel(target),UIControlState.Normal);
            b.TouchUpInside+=(_,_)=>{if(allowed?.Invoke(target)==true){if(!this.reviewRequired){var chosen=skillId;Hide();Requested?.Invoke(chosen,target);}else{selected=target;Refresh();}}};list.AddSubview(b);rows.Add((b,target));
        }
        list.ContentOffset=CGPoint.Empty;Hidden=false;SetNeedsLayout();Refresh();VisibilityChanged?.Invoke();
    }
    public void Update(bool available)
    {if(Hidden)return;if(!available){Hide();return;}Refresh();}
    public void Hide(){var visible=!Hidden;Hidden=true;selected=null;allowed=null;PublishSelection(null);if(visible)VisibilityChanged?.Invoke();}
    private void Refresh()
    {
        var heading=selected is null?$"{skillName}\nChoose a {audience}":"Review spell";
        var reviewing=selected is not null;
        var text=selected is {} target?$"Cast {skillName} on {name(target)}?":null;
        var layoutChanged=title.Text!=heading || list.Hidden!=reviewing;
        if(title.Text!=heading)title.Text=heading;
        if(list.Hidden!=reviewing)list.Hidden=reviewing;
        if(well.Hidden==reviewing)well.Hidden=!reviewing;
        if(cast.Hidden==reviewing)cast.Hidden=!reviewing;
        var backTitle=reviewing?"Back":"Cancel";
        if(back.CurrentTitle!=backTitle)back.SetTitle(backTitle,UIControlState.Normal);
        foreach(var row in rows){var enabled=allowed?.Invoke(row.Target)==true;if(row.Button.Enabled!=enabled)row.Button.Enabled=enabled;}
        var ready=selected is {} chosen && allowed?.Invoke(chosen)==true;
        if(cast.Enabled!=ready)cast.Enabled=ready;
        if(reviewing && !ready)text=$"This {audience} is no longer available. Go back to choose another {audience}.";
        layoutChanged|=review.Text!=text;
        if(review.Text!=text)review.Text=text;
        PublishSelection(ready?selected:null);
        if(layoutChanged)SetNeedsLayout();
    }
    public override void LayoutSubviews()
    {
#if DEBUG
        layoutPasses++;
#endif
        base.LayoutSubviews();var w=Math.Min(430,Bounds.Width-28);
        var content=selected is null?Math.Clamp(rows.Count*52+162,266,450):Math.Max(238,review.SizeThatFits(new CGSize(w-56,500)).Height+150);
        var area=PresentationArea.IsEmpty || PresentationArea.Height<250?new CGRect(0,SafeAreaInsets.Top,Bounds.Width,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom):PresentationArea;
        var h=Math.Min(content,area.Height-12);
        panel.Frame=new CGRect((Bounds.Width-w)/2,area.Y+(area.Height-h)/2,w,h);panel.Subviews[0].Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,52);list.Frame=well.Frame=new CGRect(14,72,w-28,h-146);
        for(var i=0;i<rows.Count;i++)rows[i].Button.Frame=new CGRect(8,8+i*52,w-44,46);list.ContentSize=new CGSize(w-28,rows.Count*52+16);
        review.Frame=new CGRect(14,12,w-56,well.Bounds.Height-24);
        var half=(w-42)/2;back.Frame=new CGRect(14,h-58,half,44);cast.Frame=new CGRect(w/2+7,h-58,half,44);
    }
    protected override void Dispose(bool disposing)
    {if(disposing){foreach(var row in rows)row.Button.Dispose();wood.Dispose();button.Dispose();}base.Dispose(disposing);}
}

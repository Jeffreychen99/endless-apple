using UIKit;
using CoreGraphics;
using Foundation;
namespace Endless.Apple.iOS;

/// <summary>Darken all button artwork while held; cancellation restores its normal appearance.</summary>
public class HudButton : UIButton
{
    private readonly UIView shade = new() { BackgroundColor=UIColor.FromRGBA(0,0,0,55),UserInteractionEnabled=false,Hidden=true };
    private readonly UIImageView actionFill=new(){UserInteractionEnabled=false,IsAccessibilityElement=false,ContentMode=UIViewContentMode.ScaleAspectFit,Hidden=true};
    private UIImage? captionImage;
    private NSAttributedString? lastFillSource;
    private bool lastCaptionEnabled;
    public HudButton():base(){AddSubview(actionFill);AddSubview(shade);}
    // Detailed content rows can opt out; symbol-only controls retain their own font.
    public bool IsTextAction {get;set;}=true;
    private nfloat? actionSize;
    private UIView? cooldownShade,cooldownTrack,cooldownFill;
    private double cooldownProgress;
    private int lastCooldown=-1,lastCooldownDuration;
    internal void SetCooldown(int remaining,int duration)
    {
        Enabled=remaining<=0;
        AccessibilityValue=remaining>0?$"Available in {(int)Math.Ceiling(remaining/1000d)} seconds":null;
        ShowCooldown(remaining,duration);
    }
    protected void ShowCooldown(int remaining,int duration)
    {
        if(lastCooldown==remaining && lastCooldownDuration==duration)return;
        lastCooldown=remaining;lastCooldownDuration=duration;
        var active=remaining>0;
        if(active && cooldownShade is null)
        {
            cooldownShade=new UIView{UserInteractionEnabled=false,BackgroundColor=UIColor.FromRGBA(100,100,100,110)};
            cooldownTrack=new UIView{UserInteractionEnabled=false,BackgroundColor=UIColor.FromRGB(52,46,36)};
            cooldownFill=new UIView{UserInteractionEnabled=false,BackgroundColor=UIColor.FromRGB(191,175,128)};
            AddSubviews(cooldownShade,cooldownTrack,cooldownFill);
        }
        cooldownProgress=duration<=0?1:Math.Clamp(1-(double)remaining/duration,0,1);
        if(cooldownShade is null)return;
        cooldownShade.Hidden=cooldownTrack!.Hidden=cooldownFill!.Hidden=!active;
        LayoutCooldown();
    }
    private void LayoutCooldown()
    {
        if(cooldownShade is null)return;
        cooldownShade.Frame=Bounds;
        cooldownTrack!.Frame=new CGRect(5,Math.Max(0,Bounds.Height-7),Math.Max(0,Bounds.Width-10),3);
        cooldownFill!.Frame=new CGRect(5,cooldownTrack.Frame.Y,cooldownTrack.Frame.Width*cooldownProgress,3);
        BringSubviewToFront(cooldownShade);BringSubviewToFront(cooldownTrack);BringSubviewToFront(cooldownFill);
    }
    internal void UseActionLettering(nfloat size)
    {
        actionSize=size*1.35f;
        SetTitle(Title(UIControlState.Normal),UIControlState.Normal);
    }
    public override void SetTitle(string? title,UIControlState forState)
    {
        base.SetTitle(title,forState);
        if(actionSize is null && IsTextAction && title?.Any(char.IsLetter)==true)
        {
            actionSize=23;
            TitleLabel!.AdjustsFontSizeToFitWidth=true;TitleLabel.MinimumScaleFactor=.65f;
        }
        if(actionSize is not {} size)return;
        if(title is null)
        {
            base.SetAttributedTitle(null,forState);
            if(forState==UIControlState.Normal)base.SetAttributedTitle(null,UIControlState.Disabled);
            return;
        }
        using var lettering=EoTypography.Title(title,size);
        base.SetAttributedTitle(lettering,forState);
        if(forState==UIControlState.Normal)
        {
            using var disabled=new Foundation.NSAttributedString(title,new UIStringAttributes{
                Font=EoTypography.Action(size),ForegroundColor=UIColor.FromRGB(148,128,90),
                StrokeColor=EoTypography.ActionOutline,StrokeWidth=EoTypography.OutlineWidth(size)});
            base.SetAttributedTitle(disabled,UIControlState.Disabled);
        }
    }
    public override bool Selected
    {get=>base.Selected;set{if(base.Selected==value)return;base.Selected=value;RefreshPress();}}
    public override bool Highlighted
    {
        get=>base.Highlighted;
        set {if(base.Highlighted==value)return;base.Highlighted=value;RefreshPress();}
    }
    private void RefreshPress()
    {
        shade.Hidden=!(Selected||Highlighted);
        shade.BackgroundColor=UIColor.FromRGBA(0,0,0,Highlighted?85:45);
        shade.Layer.BorderWidth=Highlighted?2:0;
        shade.Layer.BorderColor=UIColor.FromRGB(91,59,24).CGColor;
        BringSubviewToFront(shade);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        // Use a cached image per caption/state. Native UILabel fitting must not
        // independently change the outline and fill or thin the approved strokes.
        var title=CurrentAttributedTitle;
        var titleFont=title is {Length:>0}?title.GetAttributes(0,out _)[UIStringAttributeKey.Font] as UIFont:null;
        var styled=titleFont?.Name=="EOHandPaintedPixel-Regular" && CurrentImage is null;
        actionFill.Hidden=!styled;
        if(TitleLabel is {} label)label.Hidden=styled;
        if(styled && title is not null)
        {
            if(!Equals(lastFillSource,title) || lastCaptionEnabled!=Enabled)
            {
                var image=RenderCaption(title);
                actionFill.Image=image;captionImage?.Dispose();captionImage=image;lastFillSource=title;lastCaptionEnabled=Enabled;
            }
            var insets=ContentEdgeInsets;
            var width=Math.Max(1,Bounds.Width-insets.Left-insets.Right-6);
            var height=Math.Max(1,Bounds.Height-insets.Top-insets.Bottom-4);
            var natural=captionImage!.Size;
            var scale=Math.Min(1,Math.Min(width/natural.Width,height/natural.Height));
            actionFill.Frame=new CGRect(insets.Left+(width+6-natural.Width*scale)/2,
                insets.Top+(height+4-natural.Height*scale)/2,natural.Width*scale,natural.Height*scale);
            BringSubviewToFront(actionFill);
        }
        shade.Frame=Bounds;BringSubviewToFront(shade);LayoutCooldown();
    }
    private UIImage RenderCaption(NSAttributedString title)=>ActionCaption.Render(title,Enabled,TraitCollection.DisplayScale);
    protected override void Dispose(bool disposing)
    {
        if(disposing){actionFill.Image=null;captionImage?.Dispose();captionImage=null;}
        base.Dispose(disposing);
    }

}

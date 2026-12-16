using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class QuickCastButton:HudButton
{
    private readonly UIImageView glyph=new(){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};
    private readonly UILabel countdown=new(){Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(245,225,178),TextAlignment=UITextAlignment.Center,
        AccessibilityIdentifier="quick-cast-countdown",BackgroundColor=UIColor.FromRGBA(35,25,15,235),UserInteractionEnabled=false,Hidden=true};
    private readonly UILabel slotNumber;
    internal QuickCastButton(int slot)
    {
        AccessibilityIdentifier=slot==0?"hud-quick-cast":$"hud-quick-cast-{slot+1}";
        countdown.AccessibilityIdentifier=slot==0?"quick-cast-countdown":$"quick-cast-countdown-{slot+1}";
        slotNumber=new(){Text=SkillsView.SlotLabel(slot),Font=EoTypography.Body(10),TextColor=UIColor.FromRGB(245,225,178),UserInteractionEnabled=false,IsAccessibilityElement=false};
        glyph.Layer.MagnificationFilter=glyph.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        AddSubviews(glyph,slotNumber,countdown);
    }
    internal void Present(UIImage? image,string label,string status,bool enabled,bool ready,int seconds,string? restriction=null,bool assigned=true,int remaining=0,int duration=0)
    {
        if(glyph.Image!=image)glyph.Image=image;
        if(AccessibilityLabel!=label)AccessibilityLabel=label;
        if(AccessibilityValue!=status)AccessibilityValue=status;
        if(Enabled!=enabled)Enabled=enabled;
        ShowCooldown(remaining,duration);
        var alpha=enabled?1:.65f;if(Alpha!=alpha)Alpha=alpha;
        var text=seconds>0?$"{seconds}s":!assigned?"+":ready?"":restriction is not null
            ?restriction.Contains("TP",StringComparison.OrdinalIgnoreCase)?"TP":restriction.Contains("stamina",StringComparison.OrdinalIgnoreCase)?"STA":"!":"!";
        countdown.TextColor=seconds>0?UIColor.FromRGB(245,225,178):!assigned?UIColor.FromRGB(245,225,178):UIColor.FromRGB(247,179,120);
        if(countdown.Text!=text){countdown.Text=text;SetNeedsLayout();}
        if(countdown.Hidden!=(text.Length==0))countdown.Hidden=text.Length==0;
        BringSubviewToFront(countdown);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();glyph.Frame=new CGRect((Bounds.Width-32)/2,(Bounds.Height-32)/2,32,32);
        slotNumber.Frame=new CGRect(5,2,Bounds.Width-10,12);
        var badgeWidth=countdown.Text?.Length==1?18:36;
        countdown.Frame=new CGRect(Math.Max(0,Bounds.Width-badgeWidth-2),Bounds.Height-16-(countdown.Text?.EndsWith("s",StringComparison.Ordinal)==true?7:0),badgeWidth,16);
        BringSubviewToFront(countdown);
    }
    protected override void Dispose(bool disposing)
    {if(disposing){glyph.Dispose();slotNumber.Dispose();countdown.Dispose();}base.Dispose(disposing);}
}

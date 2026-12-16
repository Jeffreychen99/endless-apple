#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

// Windows 41366a applies four 120px diagonal corner gradients after weather.
internal sealed class DesktopEnvironmentalTint : UIView
{
    private readonly CAGradientLayer[] corners=new CAGradientLayer[4];

    internal DesktopEnvironmentalTint(WorldEnvironmentalTint tint,CGRect bounds,double age)
    {
        Frame=bounds;
        AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight;
        UserInteractionEnabled=false;AccessibilityElementsHidden=true;ClipsToBounds=true;
        var color=tint.Kind==1?UIColor.FromRGB(0,238,0):UIColor.FromRGB(238,238,238);
        using var opaque=color.ColorWithAlpha(48*2.55f/256).CGColor;
        using var transparent=color.ColorWithAlpha(0).CGColor;
        for(var i=0;i<corners.Length;i++)
        {
            var part=new CAGradientLayer
            {
                Colors=[opaque,transparent],
                StartPoint=new CGPoint(i%2,i/2),
                EndPoint=new CGPoint(.5,.5)
            };
            corners[i]=part;
            Layer.AddSublayer(part);
        }
        using var fade=CAKeyFrameAnimation.GetFromKeyPath("opacity");
        fade.Values=Enumerable.Range(0,13).Select(tick=>NSNumber.FromFloat((12-tick)/12f)).ToArray();
        fade.CalculationMode=CAAnimation.AnimationDiscrete;
        fade.Duration=WorldEnvironmentalTint.DurationMilliseconds/1000d;
        fade.TimeOffset=Math.Max(0,age);
        Layer.Opacity=0;
        Layer.AddAnimation(fade,"environmental-hit");
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var width=Bounds.Width*120/620;var height=Bounds.Height*120/300;
        for(var i=0;i<corners.Length;i++)
            corners[i].Frame=new CGRect(i%2==0?0:Bounds.Width-width,i<2?0:Bounds.Height-height,width,height);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)foreach(var corner in corners){corner.RemoveFromSuperLayer();corner.Dispose();}
        base.Dispose(disposing);
    }
}

public sealed partial class GameHudView
{
    private WorldEnvironmentalTint? shownEnvironmentalTint;
    private DesktopEnvironmentalTint? environmentalTintOverlay;
    internal void UpdateEnvironmentalTint(WorldEnvironmentalTint? tint)
    {
        if(ReferenceEquals(shownEnvironmentalTint,tint))return;
        shownEnvironmentalTint=tint;
        if(environmentalTintOverlay is {} old)
        {environmentalTintOverlay=null;old.RemoveFromSuperview();old.Dispose();}
        if(tint is null || Window is null)return;
        var age=Environment.TickCount64-tint.Started;
        if(age>=WorldEnvironmentalTint.DurationMilliseconds)return;
        environmentalTintOverlay=new(tint,World.Bounds,age/1000d);
        World.InsertSubview(environmentalTintOverlay,0);
    }
}
#endif

using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Original EO marks inside a native, independently sized recessed frame.</summary>
internal sealed class PhoneStatusMeter:UIView
{
    private readonly UIView track=new(){BackgroundColor=UIColor.FromRGB(39,29,19),ClipsToBounds=true};
    private readonly CoreAnimation.CAShapeLayer shadow=new(){FillColor=UIColor.Clear.CGColor,StrokeColor=UIColor.FromRGB(53,35,16).CGColor,LineWidth=1};
    private readonly CoreAnimation.CAShapeLayer highlight=new(){FillColor=UIColor.Clear.CGColor,StrokeColor=UIColor.FromRGB(184,137,65).CGColor,LineWidth=1};
    private readonly UIView clip=new(){ClipsToBounds=true};
    private readonly UIImageView icon,empty,full;
    private readonly UIImage[] images;
    private double fraction;
    private CGSize? laidOutSize;
    internal int GeometryBuilds {get;private set;}
    private readonly nfloat repeatWidth;
    internal PhoneStatusMeter(UIImage iconImage,UIImage emptyImage,UIImage fullImage,bool repeats=true)
    {
        UserInteractionEnabled=false;IsAccessibilityElement=true;
        images=[iconImage,emptyImage,fullImage];
        repeatWidth=repeats?emptyImage.Size.Width:0;
        icon=new(iconImage){ContentMode=UIViewContentMode.ScaleAspectFit};empty=new(emptyImage);full=new(fullImage);
        AddSubview(track);track.AddSubview(empty);track.AddSubview(clip);clip.AddSubview(full);AddSubview(icon);
        track.Layer.CornerRadius=1.5f;track.Layer.AddSublayer(shadow);track.Layer.AddSublayer(highlight);
        foreach(var view in new[]{icon,empty,full})
        {
            // Phone tiles can be downsampled as well as enlarged. Linear
            // minification blurs their authored pixel edges on device.
            view.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            view.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        }
    }
    internal double Fraction
    {
        get=>fraction;
        set{var next=double.IsFinite(value)?Math.Clamp(value,0,1):0;if(fraction==next)return;fraction=next;UpdateClip();}
    }
    internal nfloat FillWidth=>clip.Bounds.Width;
    internal nfloat TrackWidth=>empty.Bounds.Width;
    private void UpdateClip()
    {
        var content=empty.Frame;
        var next=new CGRect(content.X,content.Y,content.Width*fraction,content.Height);
        if(clip.Frame!=next)UIView.PerformWithoutAnimation(()=>clip.Frame=next);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if(laidOutSize==Bounds.Size)return;
        laidOutSize=Bounds.Size;GeometryBuilds++;
        track.Frame=new CGRect(30,3,Math.Max(0,Bounds.Width-30),16);
        icon.Frame=new CGRect(0,0,24,22);
        var available=(nfloat)Math.Max(0,track.Bounds.Width-4);
        var contentWidth=repeatWidth>0?(nfloat)Math.Floor(available/repeatWidth)*repeatWidth:available;
        var content=new CGRect(2+(available-contentWidth)/2,2,contentWidth,12);
        empty.Frame=content;full.Frame=new CGRect(0,0,content.Width,content.Height);UpdateClip();
        var width=track.Bounds.Width;var height=track.Bounds.Height;
        using var dark=new CGPath();dark.MoveToPoint(.5f,height-1);dark.AddLineToPoint(.5f,1.5f);dark.AddLineToPoint(1.5f,.5f);dark.AddLineToPoint(width-1,.5f);
        using var light=new CGPath();light.MoveToPoint(1,height-.5f);light.AddLineToPoint(width-1.5f,height-.5f);light.AddLineToPoint(width-.5f,height-1.5f);light.AddLineToPoint(width-.5f,1);
        CoreAnimation.CATransaction.Begin();CoreAnimation.CATransaction.DisableActions=true;
        shadow.Frame=highlight.Frame=track.Bounds;shadow.Path=dark;highlight.Path=light;
        CoreAnimation.CATransaction.Commit();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){shadow.Dispose();highlight.Dispose();icon.Image=empty.Image=full.Image=null;foreach(var image in images)image.Dispose();}
        base.Dispose(disposing);
    }
}

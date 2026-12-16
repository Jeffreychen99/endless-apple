#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private MapHazard? displayedHazard;
    private UIImageView? hazardLayer;
    internal void UpdateHazard(MapHazard? hazard)
    {
        if(ReferenceEquals(displayedHazard,hazard))return;
        displayedHazard=hazard;
        if(hazardLayer is {} old)
        {
            hazardLayer=null;old.RemoveFromSuperview();old.Image?.Dispose();old.Dispose();
        }
        if(hazard is null || Window is null)return;
        double age=(Environment.TickCount64-hazard.Started)/1000d;
        if(age>=2.5)return;
        var sheet=ClientAssets.For(desktopAssetRoot).Archive("gfx/gfx003.egf").OptionalBitmap(43+hazard.Kind);
        if(sheet is null || sheet.Width<620 || sheet.Height<599)return;
        var image=NativeWorldImage.CreateTransparent(sheet);
        var overlay=new UIImageView(image){Frame=World.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight,
            UserInteractionEnabled=false,AccessibilityElementsHidden=true,ContentMode=UIViewContentMode.ScaleToFill};
        hazardLayer=overlay;
        World.InsertSubview(overlay,0);
        var layer=overlay.Layer;
        layer.MagnificationFilter=CALayer.FilterNearest;
        CGRect Frame(int index)=>new(0,index*300.0/sheet.Height,620.0/sheet.Width,299.0/sheet.Height);
        var frames=CAKeyFrameAnimation.GetFromKeyPath("contentsRect");
        frames.Values=[NSValue.FromCGRect(Frame(0)),NSValue.FromCGRect(Frame(1)),NSValue.FromCGRect(Frame(0)),
            NSValue.FromCGRect(Frame(1)),NSValue.FromCGRect(Frame(0))];
        frames.KeyTimes=[0,.25f,.5f,.75f,1];frames.CalculationMode=CAAnimation.AnimationDiscrete;
        frames.Duration=.4;frames.TimeOffset=Math.Max(0,age);
        layer.ContentsRect=Frame(0);layer.AddAnimation(frames,"hazard-frames");
        var fade=CAKeyFrameAnimation.GetFromKeyPath("opacity");
        fade.Values=[NSNumber.FromDouble(240/255d),NSNumber.FromDouble(180/255d),NSNumber.FromDouble(0)];
        fade.KeyTimes=[0,.6f,1];fade.Duration=2.5;fade.TimeOffset=Math.Max(0,age);
        layer.Opacity=0;layer.AddAnimation(fade,"hazard-opacity");
    }
}
#endif

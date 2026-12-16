using CoreGraphics;
using CoreAnimation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Original desktop triangle within a full-size invisible touch target.</summary>
internal sealed class StatIncreaseButton : UIButton
{
    // The requested slimmer, taller silhouette deliberately adapts the source proportions.
    private readonly UIImageView glyph=new(){UserInteractionEnabled=false,ContentMode=UIViewContentMode.ScaleToFill};
    private UIImage? normal,bright;
    private bool lit=true,available;
    public bool Available {get=>available;set{if(available==value)return;available=value;Refresh();}}
    public StatIncreaseButton()
    {
        glyph.Layer.MagnificationFilter=glyph.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        glyph.Layer.ShadowColor=UIColor.FromRGB(255,216,80).CGColor;
        glyph.Layer.ShadowRadius=2;glyph.Layer.ShadowOffset=CGSize.Empty;
        AddSubview(glyph);
    }
    public void SetArtwork(UIImage normal,UIImage bright){this.normal=normal;this.bright=bright;Refresh();}
    public void SetBright(bool value){if(lit==value)return;lit=value;Refresh();}
    public override bool Enabled {get=>base.Enabled;set{if(base.Enabled==value)return;base.Enabled=value;Refresh();}}
    public override bool Highlighted {get=>base.Highlighted;set{if(base.Highlighted==value)return;base.Highlighted=value;Refresh();}}
    private void Refresh()
    {
        CATransaction.Begin();CATransaction.DisableActions=true;
        glyph.Image=available && lit?bright:normal;
        glyph.Alpha=!available?.3f:Highlighted?.6f:1;
        glyph.Layer.ShadowOpacity=available && lit?.85f:0;
        CATransaction.Commit();
    }
#if DEBUG
    public void VerifyFlash(bool expectedBright,bool enabled)
    {
        if(Enabled!=enabled || !available || glyph.Image!=(expectedBright?bright:normal)
            || Math.Abs(glyph.Alpha-1)>.001 || Math.Abs(glyph.Layer.ShadowOpacity-(expectedBright?.85f:0))>.001)
            throw new InvalidOperationException("Stat triangle lost the shared pulse during a walking update.");
    }
#endif
    public override void LayoutSubviews()
    {base.LayoutSubviews();glyph.Frame=new CGRect((Bounds.Width-20)/2,(Bounds.Height-15.64)/2,20,15.64);}
}

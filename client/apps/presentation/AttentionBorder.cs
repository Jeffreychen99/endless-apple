using CoreAnimation;
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Noninteractive gold ink and a small halo around a control requiring attention.</summary>
internal sealed class AttentionBorder : UIView
{
    private readonly CAShapeLayer outline=new()
    {
        FillColor=UIColor.Clear.CGColor,StrokeColor=UIColor.FromRGB(255,225,110).CGColor,
        LineWidth=2.5f,ShadowColor=UIColor.FromRGB(255,211,75).CGColor,
        ShadowOpacity=.95f,ShadowRadius=3.5f,ShadowOffset=CGSize.Empty
    };

    public AttentionBorder()
    {
        UserInteractionEnabled=false;Hidden=true;Opaque=false;IsAccessibilityElement=false;
        Layer.ZPosition=10;
        Layer.AddSublayer(outline);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var r=Bounds.Inset(2,2);
        if(r.Width<=4 || r.Height<=4)return;
        const float cut=2;
        using var path=new CGPath();
        path.MoveToPoint(r.Left+cut,r.Top);
        path.AddLineToPoint(r.Right-cut,r.Top);path.AddLineToPoint(r.Right,r.Top+cut);
        path.AddLineToPoint(r.Right,r.Bottom-cut);path.AddLineToPoint(r.Right-cut,r.Bottom);
        path.AddLineToPoint(r.Left+cut,r.Bottom);path.AddLineToPoint(r.Left,r.Bottom-cut);
        path.AddLineToPoint(r.Left,r.Top+cut);path.CloseSubpath();
        CATransaction.Begin();CATransaction.DisableActions=true;
        // Derive the halo from the stroke alpha; a solid shadow path would
        // wash gold across the quill and the entire clear center.
        outline.Frame=Bounds;outline.Path=path;
        CATransaction.Commit();
    }
}

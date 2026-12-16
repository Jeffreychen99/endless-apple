#if MACCATALYST
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Places an exchange window in the original 640×480 desktop canvas.</summary>
internal sealed class DesktopExchangePlacement(CGRect initial,CGPoint minimum,CGPoint maximum)
{
    private CGPoint position=initial.Location;
    private CGPoint dragStart;

    internal void AllowDragging(UIView owner,UIView title)
    {
        title.UserInteractionEnabled=true;
        title.AddGestureRecognizer(new UIPanGestureRecognizer(gesture=>
        {
            if(gesture.State==UIGestureRecognizerState.Began)dragStart=position;
            if(gesture.State is not (UIGestureRecognizerState.Changed or UIGestureRecognizerState.Ended))return;
            var translation=gesture.TranslationInView(owner);
            var width=owner.Bounds.Width;
            var height=owner.Bounds.Height;
            if(width<=0 || height<=0)return;
            position=new CGPoint(
                Math.Clamp(dragStart.X+translation.X*640/width,minimum.X,maximum.X),
                Math.Clamp(dragStart.Y+translation.Y*480/height,minimum.Y,maximum.Y));
            owner.SetNeedsLayout();
        }));
    }

    internal void Apply(UIView panel,CGRect bounds,CGRect? fixedBounds=null)
    {
        var sx=bounds.Width/640;
        var sy=bounds.Height/480;
        var size=fixedBounds?.Size??initial.Size;
        var origin=fixedBounds?.Location??position;
        panel.Bounds=new CGRect(CGPoint.Empty,size);
        panel.Transform=CGAffineTransform.MakeScale(sx,sy);
        panel.Center=new CGPoint((origin.X+size.Width/2)*sx,(origin.Y+size.Height/2)*sy);
    }
}
#endif

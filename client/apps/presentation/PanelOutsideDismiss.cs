using UIKit;
namespace Endless.Apple.iOS;

internal static class PanelOutsideDismiss
{
    internal static bool AcceptsTouch(UIView overlay,UIView? touched,UIButton close)=>
        !overlay.Hidden && ReferenceEquals(touched,overlay) && close.Enabled && !close.Hidden;
    internal static void Install(UIView overlay,UIButton close)=>Install(overlay,()=>close);
    internal static void Install(UIView overlay,Func<UIButton> currentClose)
    {
#if !MACCATALYST
        // Only the empty backdrop belongs to dismissal. Controls, panel padding,
        // nested dialogs and scroll content keep their own gestures.
        var tap=new UITapGestureRecognizer(()=>
        {
            var close=currentClose();
            if(close.Enabled && !close.Hidden)close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        }){CancelsTouchesInView=true};
        tap.ShouldReceiveTouch=(_,touch)=>AcceptsTouch(overlay,touch.View,currentClose());
        overlay.AddGestureRecognizer(tap);
#endif
    }
}

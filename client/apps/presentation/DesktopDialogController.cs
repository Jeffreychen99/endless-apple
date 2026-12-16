using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

// Modal keyboard focus belongs to the window's existing responder. Returning
// it on dismissal keeps arrow-key movement working after a desktop dialog.
internal abstract class DesktopDialogController:UIViewController
{
    protected UIButton? KeyboardDismiss {get;set;}
    private UIView? previousFocus;
    public override bool CanBecomeFirstResponder=>true;
    public override void ViewWillAppear(bool animated)
    {
        if(previousFocus is null && PresentingViewController?.ViewIfLoaded is {} presenter)
            previousFocus=FindResponder(presenter)??presenter.Subviews.OfType<GameHudView>().FirstOrDefault();
        base.ViewWillAppear(animated);
    }
    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        BecomeFirstResponder();
    }
    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if(PresentedViewController is not null)return;
        ResignFirstResponder();
        if(previousFocus?.Window is not null)previousFocus.BecomeFirstResponder();
        previousFocus=null;
    }
    private static UIView? FindResponder(UIView view)
    {
        if(view.IsFirstResponder)return view;
        foreach(var child in view.Subviews)
            if(FindResponder(child) is {} found)return found;
        return null;
    }
    public override void PressesBegan(NSSet<UIPress> presses,UIPressesEvent evt)
    {
        if(presses.ToArray<UIPress>().Any(p=>p.Key?.KeyCode==UIKeyboardHidUsage.KeyboardEscape) &&
            KeyboardDismiss is {Enabled:true,Hidden:false} close)
        {
            close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            return;
        }
        base.PressesBegan(presses,evt);
    }
}

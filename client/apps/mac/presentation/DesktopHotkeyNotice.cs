#if MACCATALYST
using CoreGraphics;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopHotkeyNotice : UIView
{
    private static readonly TimeSpan Duration=TimeSpan.FromMilliseconds(800);
    private readonly UIImageView icon=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
    private readonly UILabel label=new()
    {
        Font=EoTypography.Body(14),TextColor=UIColor.FromRGB(244,227,195),
        LineBreakMode=UILineBreakMode.TailTruncation,
    };
    private NSTimer? expiry;

    internal DesktopHotkeyNotice()
    {
        Hidden=true;UserInteractionEnabled=false;IsAccessibilityElement=true;
        AccessibilityIdentifier="desktop-hotkey-notice";
        BackgroundColor=UIColor.FromRGBA(30,23,14,220);
        icon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        AddSubviews(icon,label);
    }

    internal void Show(UIImage? image,string caption)
    {
        CancelExpiry();
        icon.Image=image;label.Text=caption;AccessibilityLabel=caption;
        Hidden=false;SetNeedsLayout();
        expiry=NSTimer.CreateScheduledTimer(Duration,_=>Clear());
    }

    internal void Clear()
    {
        CancelExpiry();
        Hidden=true;icon.Image=null;label.Text=null;AccessibilityLabel=null;
    }

    private void CancelExpiry()
    {
        expiry?.Invalidate();expiry?.Dispose();expiry=null;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        icon.Frame=new CGRect(6,4,28,Math.Max(0,Bounds.Height-8));
        int textStart=icon.Image is null?8:41;
        label.Frame=new CGRect(textStart,0,Math.Max(0,Bounds.Width-textStart-8),Bounds.Height);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing){Clear();icon.Dispose();label.Dispose();}
        base.Dispose(disposing);
    }
}

public sealed partial class GameHudView
{
    private readonly DesktopHotkeyNotice hotkeyNotice=new();

    private void ShowHotkeyNotice(UIImage? image,string caption)
    {
        if(!DesktopInputSettings.Read(DesktopInputSettings.HotkeyNotificationsKey))return;
        hotkeyNotice.Show(image,caption);
        BringSubviewToFront(hotkeyNotice);
    }
}
#endif

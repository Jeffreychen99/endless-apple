#if MACCATALYST
using CoreGraphics;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

// The Windows memo uses the 284×290 merchant frame and twelve lines per page
// (6cff64, 4c0788, 4dcb88). Long content remains scrollable at the same size.
internal sealed class DesktopMemo(string root,string title,string message)
    :DesktopBitmapPanel(root,52,new CGRect(49,13,284,290))
{
    private readonly UITextView text=new(new CGRect(18,45,229,197))
    {
        Editable=false,Selectable=true,BackgroundColor=UIColor.Clear,
        TextColor=UIColor.FromRGB(243,227,196),
        TextContainerInset=UIEdgeInsets.Zero,AccessibilityIdentifier="desktop-memo-text"
    };

    protected override UIImage Background()=>new DesktopHudArt(AssetRoot).CropCurrent(52,0,0,284,290);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(title,new CGRect(20,10,244,25));
        text.TextContainer.LineFragmentPadding=0;
        text.Font=EoTypography.Body(13);
        text.Text=message;
        Canvas.AddSubview(text);
        DismissButton("Close",new CGRect(92,253,90,26),()=>DismissViewController(false,null));
    }

#if DEBUG
    internal void VerifyScroll()
    {
        View!.LayoutIfNeeded();
        var first=text.ContentOffset.Y;
        text.ScrollRangeToVisible(new NSRange(message.Length-1,1));
        if(text.ContentSize.Height<=text.Bounds.Height || text.ContentOffset.Y<=first)
            throw new InvalidOperationException("The last memo row cannot be scrolled into view.");
    }
#endif
}
#endif

#if MACCATALYST
using CoreGraphics;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

// Normal Windows message art is GFX001/23, drawn at 190,100 in the 640×480 viewport.
internal sealed class DesktopMessage(string root,string title,string message,Action? accept=null):
    DesktopBitmapPanel(root,23,new CGRect(190,100,290,125))
{
    private UIButton? acceptButton;
    private bool canAccept;
    protected override UIImage Background()=>new DesktopLoginArt(AssetRoot).Crop(23,0,0,290,125);
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(title,new CGRect(20,10,250,20));
        var scroll=new UIScrollView{Frame=new CGRect(20,35,250,55)};
        var body=new UILabel{Text=message,Font=EoTypography.Body(13),Lines=0,TextColor=UIColor.FromRGB(244,223,189)};
        body.Frame=new CGRect(0,0,250,body.SizeThatFits(new CGSize(250,nfloat.MaxValue)).Height);
        scroll.AddSubview(body);scroll.ContentSize=body.Bounds.Size;Canvas.AddSubview(scroll);
        if(accept is not null)
        {
            acceptButton=Button("Accept quest",new CGRect(32,94,114,22),Accept);
            acceptButton.Enabled=canAccept;
        }
        Button(accept is null?"OK":"Close",new CGRect(accept is null?98:159,94,92,22),Close);
    }
    internal void SetAcceptEnabled(bool enabled)
    {
        canAccept=enabled;
        if(acceptButton is not null && acceptButton.Enabled!=enabled)acceptButton.Enabled=enabled;
    }
    private void Accept()
    {
        if(!canAccept)return;
        SetAcceptEnabled(false);Close();accept?.Invoke();
    }
    internal void Close()=>DismissViewController(false,null);
    public override void PressesBegan(NSSet<UIPress> presses,UIPressesEvent evt)
    {
        if(presses.ToArray<UIPress>().Any(p=>p.Key?.KeyCode==UIKeyboardHidUsage.KeyboardEscape ||
            accept is null && p.Key?.KeyCode==UIKeyboardHidUsage.KeyboardReturnOrEnter)){Close();return;}
        base.PressesBegan(presses,evt);
    }
}
#endif

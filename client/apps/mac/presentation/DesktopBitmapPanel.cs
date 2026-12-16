#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

// Place original dialog artwork and hit regions in the same 640×480 space as the desktop HUD.
internal abstract class DesktopBitmapPanel(string root,int graphic,CGRect original,int sourceY=0,int tabWidth=0):DesktopDialogController
{
    protected string AssetRoot=>root;
    protected readonly UIView Canvas=new(){Bounds=new CGRect(0,0,original.Width+tabWidth,original.Height)};
    private CGPoint origin=original.Location,dragOrigin;
    protected virtual bool Draggable=>true;
    protected virtual UIImage Background()=>new DesktopHudArt(root).Crop(graphic,0,sourceY,(int)original.Width,(int)original.Height);
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor=UIColor.Clear;
        using var raster=Background();
        var background=new UIImageView(raster){Frame=new CGRect(0,0,original.Width,original.Height)};
        background.Layer.MagnificationFilter=background.Layer.MinificationFilter=CALayer.FilterNearest;
        Canvas.AddSubview(background);View.AddSubview(Canvas);
        if(!Draggable)return;
        var title=new UIView{Frame=new CGRect(0,0,original.Width,38)};
        title.AddGestureRecognizer(new UIPanGestureRecognizer(g=>
        {
            var delta=g.TranslationInView(View);
            if(g.State==UIGestureRecognizerState.Began)dragOrigin=origin;
            origin=new CGPoint(Math.Clamp(dragOrigin.X+delta.X*640/View.Bounds.Width,0,640-Canvas.Bounds.Width),
                Math.Clamp(dragOrigin.Y+delta.Y*480/View.Bounds.Height,0,Math.Max(0,310-original.Height)));
            View.SetNeedsLayout();
        }));
        Canvas.AddSubview(title);
    }
    protected UILabel Text(string value,CGRect frame)
    {
        var label=new UILabel{Text=value,Frame=frame,Font=EoTypography.Body(13),
            TextColor=UIColor.FromRGB(243,227,196),AdjustsFontSizeToFitWidth=true};
        Canvas.AddSubview(label);return label;
    }
    protected UIButton DismissButton(string value,CGRect frame,Action action)
        =>KeyboardDismiss=Button(value,frame,action);
    protected UIButton Button(string value,CGRect frame,Action? action=null)
    {
        var b=new HudButton{Frame=frame,AccessibilityLabel=value};
        b.SetBackgroundImage(new DesktopLoginArt(root).BlankPlaque(),UIControlState.Normal);
        b.SetTitle(value,UIControlState.Normal);EoTypography.StyleAction(b,14);
        if(action is not null)b.TouchUpInside+=(_,_)=>action();
        Canvas.AddSubview(b);return b;
    }
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var bounds=View!.Bounds;
        var sx=bounds.Width/640;var sy=bounds.Height/480;
        Canvas.Transform=CGAffineTransform.MakeScale(sx,sy);
        Canvas.Center=new CGPoint((origin.X+Canvas.Bounds.Width/2)*sx,(origin.Y+original.Height/2)*sy);
    }
}
#endif

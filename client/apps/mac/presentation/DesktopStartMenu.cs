#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using System.Runtime.InteropServices;
using UIKit;

namespace Endless.Apple.iOS;

internal enum DesktopStartAction { Account, Play, Credits, Exit }

internal sealed class DesktopStartMenu : UIView
{
    private const int Width=640,Height=480;
    private readonly UIView canvas=new(){Bounds=new CGRect(0,0,Width,Height)};
    private readonly UIImage background,splash;
    private readonly UIImage[] buttonImages=new UIImage[4];
    private readonly UIButton[] actions=new UIButton[4];

    internal DesktopStartMenu(string root,string server,Action<DesktopStartAction> selected)
    {
        BackgroundColor=UIColor.Black;ClipsToBounds=true;AccessibilityViewIsModal=true;
        var art=new DesktopLoginArt(root);
        background=art.Crop(30,0,0,Width,Height);
        splash=art.Crop(41,0,0,400,400,transparentBlack:true);
        canvas.AddSubview(Artwork(background,new CGRect(0,0,Width,Height)));
        canvas.AddSubview(Artwork(splash,new CGRect(240,80,400,400)));
        string[] names=["Account","Play Game","Credits","Exit Game"];
        for(int i=0;i<actions.Length;i++)
        {
            var action=(DesktopStartAction)i;
            var button=new HudButton{Frame=new CGRect(18,281+i*40,180,40),AccessibilityLabel=names[i]};
            actions[i]=button;
            button.Layer.MagnificationFilter=button.Layer.MinificationFilter=CALayer.FilterNearest;
            var image=art.BlankPlaque();buttonImages[i]=image;
            button.SetBackgroundImage(image,UIControlState.Normal);
            button.SetTitle(names[i],UIControlState.Normal);EoTypography.StyleAction(button,18);
            button.TouchUpInside+=(_,_)=>selected(action);
            canvas.AddSubview(button);
        }
        canvas.AddSubview(new UILabel{Frame=new CGRect(28,451,265,22),Text=server,
            Font=EoTypography.Body(10),TextColor=UIColor.FromRGB(192,177,151)});
        AddSubview(canvas);
    }
    private static UIImageView Artwork(UIImage image,CGRect frame)
    {
        var view=new UIImageView(image){Frame=frame};
        view.Layer.MagnificationFilter=view.Layer.MinificationFilter=CALayer.FilterNearest;
        return view;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var scale=Math.Min(Bounds.Width/Width,Bounds.Height/Height);
        canvas.Transform=CGAffineTransform.MakeScale((NFloat)scale,(NFloat)scale);
        canvas.Center=new CGPoint(Bounds.GetMidX(),Bounds.GetMidY());
    }
#if DEBUG
    internal void Activate(DesktopStartAction action)=>actions[(int)action].SendActionForControlEvents(UIControlEvent.TouchUpInside);
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing){background.Dispose();splash.Dispose();foreach(var image in buttonImages)image.Dispose();}
        base.Dispose(disposing);
    }
}
#endif

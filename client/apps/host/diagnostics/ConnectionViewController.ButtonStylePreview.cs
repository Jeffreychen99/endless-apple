#if DEBUG
using UIKit;
using Foundation;
using CoreGraphics;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private void ShowButtonStylePreview()
    {
        // Synthetic, offline UIKit proof at phone-point dimensions. No credentials.
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var woodPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--wood-style-preview");
        var art=new DesktopLoginArt(ClientBundle.WorldAssets,woodPreview?"classic":null);
        void Style(UIButton button)
        {
            StyleLoginButton(button);
            if(woodPreview)button.SetBackgroundImage(art.BlankPlaque(),UIControlState.Normal);
        }
        var board=new UIView(new CGRect(0,0,393,540)){BackgroundColor=UIColor.FromRGB(44,34,23)};
        View.AddSubview(board);
        if(woodPreview)
        {
            var panel=new UIImageView(art.CleanPanel())
                {Frame=board.Bounds,UserInteractionEnabled=false};
            board.AddSubview(panel);
        }
        var captions=new[]{"Connect","View Credits","Create Account","Forgot Password","Login","Loadouts","Collect all","Refresh world","Paperdoll","Invite to party"};
        for(int i=0;i<captions.Length;i++)
        {
            var button=new HudButton{Frame=new CGRect(18+(i%2)*181,20+(i/2)*60,i==0?126:i==1?193:174,44)};
            board.AddSubview(button);Style(button);button.SetTitle(captions[i],UIControlState.Normal);
        }
        foreach(var (label,index) in new[]{("Disabled",0),("Selected",1),("Cancel",2)})
        {
            var button=new HudButton{Frame=new CGRect(18,340+index*60,174,44)};
            board.AddSubview(button);Style(button);
            if(index==2)button.SetAttributedTitle(EoTypography.Title(label,21.6f),UIControlState.Normal);
            else button.SetTitle(label,UIControlState.Normal);
            button.Enabled=index==1;button.Selected=index==1;
        }
        var compact=new HudButton{Frame=new CGRect(211,340,152,22)};
        board.AddSubview(compact);Style(compact);EoTypography.StyleAction(compact,11);compact.SetTitle("Invite to party",UIControlState.Normal);
        if(woodPreview)
        {
            var tile=new HudButton{Frame=new CGRect(211,395,120,120),IsTextAction=false};
            tile.SetBackgroundImage(art.BlankPlaque(control:true),UIControlState.Normal);board.AddSubview(tile);
        }
        board.SetNeedsLayout();board.LayoutIfNeeded();
        foreach(var button in board.Subviews){button.SetNeedsLayout();button.LayoutIfNeeded();}
        using var format=new UIGraphicsImageRendererFormat{Scale=3,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(board.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>board.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();
        File.WriteAllBytes(woodPreview?"/tmp/eo-classic-wood-components.png":"/tmp/g3-uikit-phone-size.png",png!.ToArray());
        Console.WriteLine("BUTTON_STYLE_PREVIEW_SAVED");
#if MACCATALYST
        Environment.Exit(0);
#endif
    }
}
#endif

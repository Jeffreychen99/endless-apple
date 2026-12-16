#if DEBUG
using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    // Offline material proof, not an emulation of the iPhone screen layout.
    private void ShowWoodPanelsPreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var art=new DesktopLoginArt(ClientBundle.WorldAssets,"classic");
        // Source evidence for the offline material comparison; never contains session data.
        foreach(var (archive,id) in new[]{("gfx002",1),("gfx001",23),("gfx001",30)})
        {
            var source=ClientAssets.For(ClientBundle.WorldAssets).Archive($"classic/{archive}.egf").Bitmap(id);
            var rgba=(byte[])source.Rgba.Clone();
            for(var a=3;a<rgba.Length;a+=4)rgba[a]=255;
            File.WriteAllBytes($"/tmp/eo-source-{archive}-{id}.png",Endless.Apple.World.WorldRenderer.Png(new Endless.Apple.World.Raster(source.Width,source.Height,rgba)));
        }
        var board=new UIView(new CGRect(0,0,910,680)){BackgroundColor=UIColor.FromRGB(44,34,23)};
        View.AddSubview(board);
        var x=12;
        foreach(var (width,height) in new[]{(210,242),(280,350),(340,620)})
        {
            var panel=new UIView(new CGRect(x,24,width,height));board.AddSubview(panel);
            panel.AddSubview(new UIImageView(art.CleanPanel()){Frame=panel.Bounds});
            var title=new UILabel{Text=$"Panel {width}",Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178),Frame=new CGRect(10,6,width-20,28)};
            panel.AddSubview(title);
            var labels=new[]{"Paperdoll","Trade","Invite to party","Ask to join party"};
            for(var i=0;i<labels.Length;i++)
            {
                var b=new HudButton{Frame=new CGRect(10,38+i*50,width-20,44)};
                b.SetBackgroundImage(art.BlankPlaque(),UIControlState.Normal);
                EoTypography.StyleAction(b,16.5f);b.SetTitle(labels[i],UIControlState.Normal);panel.AddSubview(b);
            }
            x+=width+24;
        }
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(board);
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(board.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>board.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-wood-panels.png",png!.ToArray());
        Console.WriteLine("WOOD_PANEL_PREVIEW_SAVED");
#if MACCATALYST
        Environment.Exit(0);
#endif
    }
}
#endif

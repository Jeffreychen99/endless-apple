using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>One classic desktop scene, sliced at continuous source rows to fit portrait.</summary>
public sealed class DesktopLoginBackdrop : UIView
{
    private readonly UIImageView top=new(), middle=new(), bottom=new(), splash=new(), bottomWood=new(),headroom=new();
    private readonly UIImageView middleLeft=new(),bottomLeft=new();
    private readonly UIView scene=new(){UserInteractionEnabled=false};
    private readonly CoreAnimation.CAShapeLayer sceneMask=new(){FillColor=UIColor.Black.CGColor};
    private readonly bool usesPhoneLayout;
    private readonly List<UIImage> images=[];
    private readonly List<UIImage> splashes=[];
    private int current;
    private readonly DesktopWoodFrame frame;
    public bool SelectionMode {get;set;}
    public nfloat ArtworkTop {get;set;}
    public DesktopLoginBackdrop(string root,string? archiveFolder=null,bool phoneLayout=false)
    {
        UserInteractionEnabled=false;
        splash.IsAccessibilityElement=true;splash.AccessibilityIdentifier="login-splash";splash.AccessibilityLabel="Endless Online illustration";
#if MACCATALYST
#if DEBUG
        usesPhoneLayout=phoneLayout;
#else
        usesPhoneLayout=false;
#endif
#else
        usesPhoneLayout=true;
#endif
        var folder=archiveFolder??DesktopLoginArt.ArchiveFolder;
        var art=new DesktopLoginArt(root,folder);
        if(usesPhoneLayout)
        {
            // The HUD's board fills the safe-area surround. Crop only the baked
            // side rails; consecutive landscape rows keep the integrated logo intact.
            top.Image=art.WoodSurround();images.Add(top.Image);AddSubview(top);AddSubview(scene);
            headroom.Image=art.Crop(30,300,30,100,20);images.Add(headroom.Image);scene.AddSubview(headroom);
            // Source x=11 contains the old rail's antialiased fringe; start at
            // x=12 on both slices and the gutter to exclude that vertical ink.
            // Keep the logo baked into its original landscape. Matching edge
            // columns extend the narrow left gutter when the entire scene is
            // shifted right; no separate logo patch can introduce a color seam.
            middleLeft.Image=art.Crop(30,12,12,1,188);
            bottomLeft.Image=art.Crop(30,12,200,1,270);
            foreach(var view in new[]{middleLeft,bottomLeft})
            {images.Add(view.Image!);view.ContentMode=UIViewContentMode.ScaleToFill;scene.AddSubview(view);}
            middle.Image=art.Crop(30,12,12,616,188);
            bottom.Image=art.Crop(30,12,200,616,270);
            foreach(var view in new[]{middle,bottom})
            {images.Add(view.Image!);view.ContentMode=UIViewContentMode.ScaleToFill;scene.AddSubview(view);}
            scene.Layer.Mask=sceneMask;
        }
        else
        {
            middle.Image=art.Crop(30,0,0,640,480);
            middle.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            images.Add(middle.Image);AddSubview(middle);
        }
        var archive=ClientAssets.For(root).Archive(folder+"/gfx001.egf");
        for(int id=41;id<=44;id++)
        {
            var raster=archive.OptionalBitmap(id);if(raster==null)continue;
            var rgba=(byte[])raster.Rgba.Clone();
            for(int i=0;i<rgba.Length;i+=4)if(rgba[i]==0&&rgba[i+1]==0&&rgba[i+2]==0)rgba[i+3]=0;
            // Trim transparent source padding so visible art, rather than its canvas, is centered.
            int left=raster.Width,right=0,topEdge=raster.Height,bottomEdge=0;
            for(int y=0;y<raster.Height;y++)for(int x=0;x<raster.Width;x++)if(rgba[(y*raster.Width+x)*4+3]>0){left=Math.Min(left,x);right=Math.Max(right,x);topEdge=Math.Min(topEdge,y);bottomEdge=Math.Max(bottomEdge,y);}
            int width=right-left+1,height=bottomEdge-topEdge+1;var trimmed=new byte[width*height*4];
            for(int y=0;y<height;y++)Buffer.BlockCopy(rgba,((topEdge+y)*raster.Width+left)*4,trimmed,y*width*4,width*4);
            using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,trimmed)));
            var image=UIImage.LoadFromData(data)!;images.Add(image);splashes.Add(image);
        }
        current=Random.Shared.Next(splashes.Count);splash.Image=splashes[current];
        if(usesPhoneLayout)scene.AddSubview(splash);else AddSubview(splash);
        frame=new DesktopWoodFrame(root,folder);AddSubview(frame);
        if(usesPhoneLayout)
        {
            frame.RoundedTop=true;frame.CornerWidth=64;frame.EdgeWidth=10;frame.BlackOutlines=true;
        }
        else
        {
            // Preserve the desktop composition and its existing framing behavior.
            bottomWood.Image=art.Crop(30,0,470,640,10);images.Add(bottomWood.Image!);AddSubview(bottomWood);
        }
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if(!usesPhoneLayout)
        {
            middle.Frame=Bounds;
            splash.ContentMode=UIViewContentMode.ScaleAspectFit;
            splash.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            var width=Bounds.Width*(SelectionMode?.5:.58);
            var scale=Math.Min(width/splash.Image!.Size.Width,(Bounds.Height*.85)/splash.Image.Size.Height);
            var size=new CGSize(splash.Image.Size.Width*scale,splash.Image.Size.Height*scale);
            splash.Frame=new CGRect(SelectionMode?0:Bounds.Width-size.Width,Bounds.Height-size.Height,size.Width,size.Height);
            frame.Hidden=bottomWood.Hidden=true;
            return;
        }
        var cap=SafeAreaInsets.Top+10*Bounds.Width/640;
        var sceneWidth=Math.Max(0,Bounds.Width-2*frame.EdgeWidth);var sceneScale=sceneWidth/616;
        top.Frame=scene.Frame=Bounds;
        const int logoInset=14;
        headroom.Frame=new CGRect(frame.EdgeWidth,cap,sceneWidth,logoInset);
        // The original logo's leftmost ink is at source x=18, six pixels
        // inside the landscape crop. Align that ink with the 24pt content margin
        // while preserving the logo's source scale and the continuous landscape.
        var logoShift=Math.Max(0,24-frame.EdgeWidth-6*sceneScale);
        var middleY=cap+logoInset;var middleHeight=188*sceneScale;
        var bottomY=middleY+middleHeight;var bottomHeight=Math.Max(0,Bounds.Height-bottomY);
        var overlap=1/(Window?.Screen.Scale??UIScreen.MainScreen.Scale);
        middleLeft.Frame=new CGRect(frame.EdgeWidth,middleY,logoShift+overlap,middleHeight);
        bottomLeft.Frame=new CGRect(frame.EdgeWidth,bottomY,logoShift+overlap,bottomHeight);
        middle.Frame=new CGRect(frame.EdgeWidth+logoShift,middleY,sceneWidth,middleHeight);
        bottom.Frame=new CGRect(frame.EdgeWidth+logoShift,bottomY,sceneWidth,bottomHeight);
        splash.ClipsToBounds=true;splash.ContentMode=UIViewContentMode.ScaleAspectFit;
        var maxHeight=Math.Max(0,Math.Min(Bounds.Height*(SelectionMode?.48:.43),Bounds.Height-ArtworkTop));
        var image=splash.Image!;var artScale=Math.Min((Bounds.Width-24)/image.Size.Width,maxHeight/image.Size.Height);
        var artWidth=image.Size.Width*artScale;var artHeight=image.Size.Height*artScale;
        splash.Frame=new CGRect((Bounds.Width-artWidth)/2,Bounds.Height-artHeight,artWidth,artHeight);
        // Same HUD geometry, positioned below the login scene's safe-area cap.
        // This one frame owns every rail, including the illustration's bottom edge.
        frame.Frame=Bounds;frame.TopInset=cap;frame.SetNeedsLayout();
        using var opening=frame.CreateOpeningPath();
        CoreAnimation.CATransaction.Begin();CoreAnimation.CATransaction.DisableActions=true;
        sceneMask.Frame=Bounds;sceneMask.Path=opening;
        CoreAnimation.CATransaction.Commit();
    }
    public void RefreshSplash(){current=(current+Random.Shared.Next(1,splashes.Count))%splashes.Count;splash.Image=splashes[current];}
    protected override void Dispose(bool disposing){if(disposing){scene.Layer.Mask=null;sceneMask.Dispose();foreach(var image in images)image.Dispose();}base.Dispose(disposing);}
}

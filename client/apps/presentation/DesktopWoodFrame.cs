using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Tiled perimeter pieces; never stretches a decorated panel through its center.</summary>
internal sealed class DesktopWoodFrame: UIView
{
    private readonly UIView left=new(),right=new(),top=new(),bottom=new();
    private readonly List<UIImage> images=[];
    private readonly UIImageView upperLeft=new(),upperRight=new(),roundedTopStrip=new(),topExtension=new(),topExtensionEdge=new();
    private readonly CoreAnimation.CAShapeLayer ink=new(){FillColor=UIColor.Clear.CGColor,StrokeColor=UIColor.Black.CGColor,LineWidth=1};
    private readonly List<CGPoint> cornerBoundary=[];
    private readonly bool classicTimber;
    private readonly CoreAnimation.CAShapeLayer crownMask=new(){FillColor=UIColor.Black.CGColor,FillRule=CoreAnimation.CAShapeLayer.FillRuleEvenOdd};
    public bool BlackOutlines {get;set;}
    public IReadOnlyList<nfloat> HorizontalSeams {get;set;}=[];
    public CGRect? Aperture {get;set;}
    public bool RoundedTop {get;set;}
    public nfloat TopInset {get;set;}
    public nfloat TopTimberHeight {get;set;}
    public nfloat CornerWidth {get;set;}=38;
    public nfloat EdgeWidth {get;set;}=10;
    private bool showsTop=true;
    public bool ShowsTop {set{showsTop=value;top.Hidden=!value;}}
    public DesktopWoodFrame(string root,string? archiveFolder=null)
    {
        UserInteractionEnabled=false;BackgroundColor=UIColor.Clear;
        var folder=archiveFolder??DesktopLoginArt.ArchiveFolder;
        var source=ClientAssets.For(root).Archive(folder+"/gfx002.egf").Bitmap(1);
        var material=new WoodFrameTexture(ClientAssets.For(root).Archive(folder+"/gfx001.egf").Bitmap(23));
        UIImage Rail(int length,int thickness,bool vertical,bool reverse=false,int phase=0)
        {
            var pixels=material.Rail(length,thickness,vertical,reverse,phase);
            return DesktopHudArt.Crop(pixels,0,0,pixels.Width,pixels.Height,false);
        }
        // Complete mirrored grain periods keep tile boundaries continuous.
        const int railPeriod=1680;
        UIImage OriginalRail(int x,int y,int width,int height)
        {
            var rgba=new byte[width*height*4];
            for(var row=0;row<height;row++)
                Buffer.BlockCopy(source.Rgba,((y+row)*source.Width+x)*4,rgba,row*width*4,width*4);
            for(var alpha=3;alpha<rgba.Length;alpha+=4)rgba[alpha]=255;
            return DesktopHudArt.Crop(new Endless.Apple.World.Raster(width,height,rgba),0,0,width,height,false);
        }
        void Set(UIView view,UIImage image)
        {
            images.Add(image);view.BackgroundColor=UIColor.FromPatternImage(image);AddSubview(view);
        }
        var classic=folder=="classic";classicTimber=classic;
        var cap=new DesktopLoginArt(root,folder).WoodSurround();
        images.Add(cap);topExtension.Image=cap;topExtension.Hidden=true;
        topExtension.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        AddSubview(topExtension);
        // The classic perimeter and its rounded corners are one authored material.
        // Do not substitute the credential-panel bevel for these outer rails.
        Set(left,classic?OriginalRail(0,54,10,254):Rail(railPeriod,10,true,phase:31));
        Set(right,classic?OriginalRail(630,54,10,254):Rail(railPeriod,10,true,true,113));
        Set(top,classic?OriginalRail(100,0,440,8):Rail(railPeriod,8,false,phase:17));
        Set(bottom,classic?OriginalRail(100,472,440,8):Rail(railPeriod,8,false,true,89));
        // Ignore the source frame's outer ink at x<10; trace only the opening.
        for(var y=0;y<54;y++)for(var x=10;x<64;x++)
        {
            var i=(y*source.Width+x)*4;
            if(source.Rgba[i]==0 && source.Rgba[i+1]==0 && source.Rgba[i+2]==0)
            {cornerBoundary.Add(new CGPoint(x-.5,y+.5));break;}
        }
        UIImage Corner(int x){var pixels=new byte[64*54*4];for(int y=0;y<54;y++)for(int col=0;col<64;col++){var i=(y*64+col)*4;Buffer.BlockCopy(source.Rgba,(y*source.Width+x+col)*4,pixels,i,4);if(pixels[i]==0&&pixels[i+1]==0&&pixels[i+2]==0)pixels[i+3]=0;}using var data=Foundation.NSData.FromArray(Endless.Apple.World.WorldRenderer.Png(new Endless.Apple.World.Raster(64,54,pixels)));return UIImage.LoadFromData(data)!;}
        upperLeft.Image=Corner(0);upperRight.Image=Corner(576);
        using var topRail=classic?OriginalRail(100,0,440,8):Rail(railPeriod,8,false,phase:17);
        var strip=topRail.CreateResizableImage(UIEdgeInsets.Zero,UIImageResizingMode.Tile);
        images.Add(strip);roundedTopStrip.Image=strip;AddSubview(roundedTopStrip);
        topExtensionEdge.Image=strip;
        topExtensionEdge.Layer.BorderWidth=.5f;topExtensionEdge.Layer.BorderColor=UIColor.FromRGB(47,31,15).CGColor;
        AddSubview(topExtensionEdge);
        foreach(var corner in new[]{upperLeft,upperRight}){images.Add(corner.Image!);corner.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;AddSubview(corner);}
        Layer.AddSublayer(ink);
    }
    internal nfloat ContentInsetAt(nfloat y)
    {
        if(!RoundedTop)return EdgeWidth;
        var scale=CornerWidth/64;var local=(y-TopInset)/scale;
        var inset=CornerWidth;
        foreach(var point in cornerBoundary)
        {
            if(point.Y>local)break;
            inset=point.X*scale+1;
        }
        return (nfloat)Math.Max(EdgeWidth,inset);
    }
    // The scene mask and visible inner outline must follow the same aperture.
    internal CGPath CreateOpeningPath()
    {
        var path=new CGPath();var l=EdgeWidth-.5f;var r=Bounds.Width-EdgeWidth+.5f;
        if(RoundedTop)
        {
            var scale=CornerWidth/64;
            path.MoveToPoint(CornerWidth,TopInset+(classicTimber && cornerBoundary.Count>0?cornerBoundary[0].Y:7.5f)*scale);
            path.AddLineToPoint(Bounds.Width-CornerWidth,TopInset+(classicTimber && cornerBoundary.Count>0?cornerBoundary[0].Y:7.5f)*scale);
            foreach(var p in cornerBoundary)path.AddLineToPoint(Bounds.Width-p.X*scale,TopInset+p.Y*scale);
            path.AddLineToPoint(r,Bounds.Height-8+.5f);path.AddLineToPoint(l,Bounds.Height-8+.5f);
            foreach(var p in cornerBoundary.AsEnumerable().Reverse())path.AddLineToPoint(p.X*scale,TopInset+p.Y*scale);
            path.CloseSubpath();
        }
        else path.AddRect(new CGRect(l,showsTop?7.5f:.5f,r-l,Bounds.Height-(showsTop?15:8)));
        return path;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();left.Frame=new CGRect(0,0,EdgeWidth,Bounds.Height);right.Frame=new CGRect(Bounds.Width-EdgeWidth,0,EdgeWidth,Bounds.Height);
        topExtension.Hidden=topExtensionEdge.Hidden=TopTimberHeight<=0;
        topExtension.Frame=new CGRect(0,0,Bounds.Width,Math.Max(0,TopTimberHeight-8));
        topExtensionEdge.Frame=new CGRect(0,Math.Max(0,TopTimberHeight-8),Bounds.Width,8);
        // Cover the old upper opening outline without moving rounded corners
        // into the status controls. The full rail ends exactly above them.
        BringSubviewToFront(topExtension);BringSubviewToFront(topExtensionEdge);
        upperLeft.Hidden=upperRight.Hidden=roundedTopStrip.Hidden=!RoundedTop;
        top.Hidden=RoundedTop||!showsTop;
        var cornerHeight=CornerWidth*54/64;
        // Extend straight rails beneath the transparent corner images by one
        // physical pixel. Fractional safe-area placement otherwise leaves hairline
        // cracks where separately rasterized views merely touch.
        var overlap=1/(Window?.Screen.Scale??UIScreen.MainScreen.Scale);
        roundedTopStrip.Frame=new CGRect(CornerWidth-overlap,TopInset,Bounds.Width-2*CornerWidth+2*overlap,8*CornerWidth/64);
        if(RoundedTop)
        {
            var start=TopInset+cornerHeight-overlap;
            left.Frame=new CGRect(0,start,EdgeWidth,Math.Max(0,Bounds.Height-start));
            right.Frame=new CGRect(Bounds.Width-EdgeWidth,start,EdgeWidth,Math.Max(0,Bounds.Height-start));
        }
        upperLeft.Frame=new CGRect(0,TopInset,CornerWidth,cornerHeight);
        upperRight.Frame=new CGRect(Bounds.Width-CornerWidth,TopInset,CornerWidth,cornerHeight);
        // A single, globally aligned timber surface owns the classic curved crown.
        // Separate source corners end at row 10, not the centre strip's row 8;
        // tiling each piece independently created a visible step and grain reset.
        var continuousCrown=classicTimber && RoundedTop;
        topExtension.Layer.Mask=continuousCrown?crownMask:null;
        if(continuousCrown)
        {
            topExtension.Hidden=false;topExtensionEdge.Hidden=true;
            upperLeft.Hidden=upperRight.Hidden=roundedTopStrip.Hidden=true;
            topExtension.Frame=Bounds;SendSubviewToBack(topExtension);
            using var maskPath=new CGPath();maskPath.AddRect(Bounds);
            using var opening=CreateOpeningPath();maskPath.AddPath(opening);
            CoreAnimation.CATransaction.Begin();CoreAnimation.CATransaction.DisableActions=true;
            crownMask.Frame=Bounds;crownMask.Path=maskPath;
            CoreAnimation.CATransaction.Commit();
        }
        top.Frame=new CGRect(0,0,Bounds.Width,8);
        bottom.Frame=new CGRect(0,Bounds.Height-8,Bounds.Width,8);
        ink.Hidden=!BlackOutlines;
        if(BlackOutlines)
        {
            using var path=new CGPath();var l=EdgeWidth-.5f;var r=Bounds.Width-EdgeWidth+.5f;
            path.AddRect(Bounds.Inset(.5f,.5f));
            using var opening=CreateOpeningPath();path.AddPath(opening);
            foreach(var y in HorizontalSeams){path.MoveToPoint(l,y-.5f);path.AddLineToPoint(r,y-.5f);}
            if(Aperture is {} aperture)path.AddRect(aperture);
            CoreAnimation.CATransaction.Begin();CoreAnimation.CATransaction.DisableActions=true;
            ink.Frame=Bounds;ink.Path=path;
            CoreAnimation.CATransaction.Commit();
        }
    }
    protected override void Dispose(bool disposing){if(disposing){topExtension.Layer.Mask=null;crownMask.Dispose();foreach(var image in images)image.Dispose();}base.Dispose(disposing);}
}

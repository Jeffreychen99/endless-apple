using CoreGraphics;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Light stone panel with the classic sword in a silhouette-shaped recess.</summary>
internal sealed class DecorativeSwordFooter : UIView
{
    private readonly UIImage stone;
    private readonly UIImage sword;
    private readonly CGSize metalSize;
    private const int RecessPadding=4;
    private readonly UIImageView swordView=new(){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};

    public DecorativeSwordFooter(string root)
    {
        UserInteractionEnabled=false;AccessibilityElementsHidden=true;Opaque=false;
        stone=ClientBundle.Image("Assets/sword-footer-stone.png");
        // Classic gfx002/1 sword well. Metal is cool grey/blue; the surrounding
        // stone is warm ochre. Key that background in the native sprite adapter.
        var source=ClientAssets.For(root).Archive("classic/gfx002.egf").Bitmap(1);
        const int left=18,top=338,width=36,height=124;
        var pixels=new byte[width*height*4];
        var minX=width;var minY=height;var maxX=0;var maxY=0;
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var from=((top+y)*source.Width+left+x)*4;var to=(y*width+x)*4;
            var r=source.Rgba[from];var g=source.Rgba[from+1];var b=source.Rgba[from+2];
            if(b<r-24 || b<g-16)continue;
            Buffer.BlockCopy(source.Rgba,from,pixels,to,4);pixels[to+3]=255;
            minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
        }
        var cropWidth=maxX-minX+1;var cropHeight=maxY-minY+1;
        var horizontal=new byte[cropWidth*cropHeight*4];
        for(var y=0;y<cropHeight;y++)for(var x=0;x<cropWidth;x++)
            Buffer.BlockCopy(pixels,((minY+y)*width+minX+x)*4,horizontal,((cropWidth-1-x)*cropHeight+y)*4,4);
        metalSize=new CGSize(cropHeight,cropWidth);
        var inset=RecessedSword(cropHeight,cropWidth,horizontal);
        using var data=NSData.FromArray(WorldRenderer.Png(inset));
        sword=UIImage.LoadFromData(data)!;swordView.Image=sword;
        swordView.Layer.MagnificationFilter=swordView.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        AddSubview(swordView);
    }

    private static Raster RecessedSword(int width,int height,byte[] metal)
    {
        var w=width+RecessPadding*2;var h=height+RecessPadding*2;
        var well=new bool[w*h];
        // Trace the actual blade, guard and hilt, including the spaces between
        // them. A two-source-pixel clearance makes a fitted stone depression.
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            if(metal[(y*width+x)*4+3]==0)continue;
            for(var dy=-2;dy<=2;dy++)for(var dx=-2;dx<=2;dx++)
                if(dx*dx+dy*dy<=5)well[(y+RecessPadding+dy)*w+x+RecessPadding+dx]=true;
        }
        bool InWell(int x,int y)=>x>=0 && y>=0 && x<w && y<h && well[y*w+x];
        var rgba=new byte[w*h*4];
        for(var y=0;y<h;y++)for(var x=0;x<w;x++)
        {
            var i=(y*w+x)*4;
            // Inset lighting: dark upper/left cut, pale lower/right lip.
            // Keep the stone texture visible through the shaded cavity.
            if(InWell(x,y))
            {rgba[i]=120;rgba[i+1]=84;rgba[i+2]=38;rgba[i+3]=150;}
            else if(InWell(x+1,y+1))
            {rgba[i]=94;rgba[i+1]=64;rgba[i+2]=28;rgba[i+3]=170;}
            else if(InWell(x-1,y-1))
            {rgba[i]=255;rgba[i+1]=236;rgba[i+2]=187;rgba[i+3]=220;}
        }
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var from=(y*width+x)*4;
            if(metal[from+3]!=0)Buffer.BlockCopy(metal,from,rgba,((y+RecessPadding)*w+x+RecessPadding)*4,4);
        }
        return new Raster(w,h,rgba);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        // Extra tray height is breathing room, rather than a larger sword.
        var scale=Math.Max(0,Math.Min(((double)Bounds.Width-20)/metalSize.Width,Math.Min(34,(double)Bounds.Height-14)/metalSize.Height));
        swordView.Frame=new CGRect((Bounds.Width-sword.Size.Width*scale)/2,(Bounds.Height-sword.Size.Height*scale)/2,sword.Size.Width*scale,sword.Size.Height*scale);
        SetNeedsDisplay();
    }

    public override void Draw(CGRect rect)
    {
        using var context=UIGraphics.GetCurrentContext();
        if(context is null || Bounds.Width<8 || Bounds.Height<8)return;
        // All four corners sit inside the surrounding wood. The stone floor
        // lies below a dark upper/left cut with a quiet lower/right catchlight.
        using var cutout=UIBezierPath.FromRoundedRect(Bounds.Inset(.5f,.5f),6);
        context.SetFillColor(UIColor.FromRGB(86,59,27).CGColor);cutout.Fill();
        var floor=Bounds.Inset(1.5f,1.5f);
        using var well=UIBezierPath.FromRoundedRect(floor,5);
        context.SaveState();well.AddClip();
        var scale=Math.Max(Bounds.Width/stone.Size.Width,Bounds.Height/stone.Size.Height);
        stone.Draw(new CGRect(Bounds.GetMidX()-stone.Size.Width*scale/2,Bounds.GetMidY()-stone.Size.Height*scale/2,stone.Size.Width*scale,stone.Size.Height*scale));
        using var cut=new CGPath();
        cut.MoveToPoint(floor.Left,floor.Bottom-5);cut.AddLineToPoint(floor.Left,floor.Top+5);
        cut.AddQuadCurveToPoint(floor.Left,floor.Top,floor.Left+5,floor.Top);
        cut.AddLineToPoint(floor.Right-5,floor.Top);
        cut.AddQuadCurveToPoint(floor.Right,floor.Top,floor.Right,floor.Top+5);
        context.AddPath(cut);context.SetStrokeColor(UIColor.FromRGBA(54,33,12,120).CGColor);context.SetLineWidth(3);context.StrokePath();
        context.AddPath(cut);context.SetStrokeColor(UIColor.FromRGBA(54,33,12,180).CGColor);context.SetLineWidth(1);context.StrokePath();
        using var lip=new CGPath();
        lip.MoveToPoint(floor.Left,floor.Bottom-5);
        lip.AddQuadCurveToPoint(floor.Left,floor.Bottom,floor.Left+5,floor.Bottom);
        lip.AddLineToPoint(floor.Right-5,floor.Bottom);
        lip.AddQuadCurveToPoint(floor.Right,floor.Bottom,floor.Right,floor.Bottom-5);
        lip.AddLineToPoint(floor.Right,floor.Top+5);
        context.AddPath(lip);context.SetStrokeColor(UIColor.FromRGBA(255,235,188,135).CGColor);context.SetLineWidth(.75f);context.StrokePath();
        context.RestoreState();
    }

    protected override void Dispose(bool disposing)
    {if(disposing){stone.Dispose();sword.Dispose();}base.Dispose(disposing);}
}

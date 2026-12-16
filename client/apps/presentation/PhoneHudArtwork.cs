using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Current-client status ink, separated from the baked meter wood.</summary>
internal static class PhoneHudArtwork
{
    // Status symbols deliberately use the current sheet on both hosts. Classic
    // gfx002/58 has different pink hearts/tool/star artwork, not the approved HUD.
    private static Raster Sheet(string root)=>ClientAssets.For(root).Archive("gfx/gfx002.egf").Bitmap(58);

    public static UIImage StatusIcon(string root,int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if(index>3)throw new ArgumentOutOfRangeException(nameof(index));
        const int width=18,height=13;var source=Sheet(root);
        var pixels=Copy(source,index*110,14,width,height);
        var ink=new bool[width*height];
        for(var i=0;i<ink.Length;i++)ink[i]=IsInk(pixels,i*4);
        FillEnclosed(ink,width,height);KeepLargest(ink,width,height);
        return Image(pixels,ink,width,height,true,refineOutline:true,repairOutline:index==2);
    }

    public static UIImage StatusTile(string root,int index,bool filled)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if(index>3)throw new ArgumentOutOfRangeException(nameof(index));
        const int sourceWidth=89,sourceHeight=9;
        var density=(int)Math.Max(1,Math.Round(UIScreen.MainScreen.Scale));
        var source=Sheet(root);var full=Copy(source,index*110+18,16,sourceWidth,sourceHeight);
        var pixels=filled?full:Copy(source,index*110+18,2,sourceWidth,sourceHeight);
        var ink=new bool[sourceWidth*sourceHeight];
        for(var i=0;i<ink.Length;i++)ink[i]=IsInk(full,i*4);
        FillEnclosed(ink,sourceWidth,sourceHeight);
        if(!filled)for(var i=0;i<ink.Length;i++){pixels[i*4]=24;pixels[i*4+1]=19;pixels[i*4+2]=12;}
        bool Column(int x)
        {for(var y=0;y<sourceHeight;y++)if(ink[y*sourceWidth+x])return true;return false;}
        var left=0;while(left<sourceWidth&&!Column(left))left++;
        var right=left;
        if(index==2)
        {right=sourceWidth;while(right>left&&!Column(right-1))right--;}
        else while(right<sourceWidth&&Column(right))right++;
        var top=sourceHeight;var bottom=-1;
        for(var y=0;y<sourceHeight;y++)for(var x=left;x<right;x++)
            if(ink[y*sourceWidth+x]){top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
        if(right<=left||bottom<top)throw new InvalidOperationException("Status glyph is missing.");
        var sourceInkHeight=bottom-top+1;var sourceInkWidth=right-left;
        // Rasterize directly at display density to avoid UIKit downsampling
        // oversized tiles. Repeat whole symbols; never squash a full strip.
        var glyphHeight=(index==2?8:10)*density;
        var glyphWidth=(int)Math.Round(sourceInkWidth*(double)glyphHeight/sourceInkHeight);
        var gap=index==2?0:2*density;var width=glyphWidth+gap;var height=12*density;
        var result=new byte[width*height*4];var alpha=new bool[width*height];
        var ox=gap/2;var oy=(height-glyphHeight)/2;
        for(var y=0;y<glyphHeight;y++)for(var x=0;x<glyphWidth;x++)
        {
            var sx=left+x*sourceInkWidth/glyphWidth;var sy=top+y*sourceInkHeight/glyphHeight;
            var src=sy*sourceWidth+sx;if(!ink[src])continue;
            var dst=(oy+y)*width+ox+x;Buffer.BlockCopy(pixels,src*4,result,dst*4,4);alpha[dst]=true;
        }
        using var image=Image(result,alpha,width,height,false);
        var scaled=UIImage.FromImage(image.CGImage!,density,UIImageOrientation.Up);
        if(index==2)return scaled;
        using(scaled)return scaled.CreateResizableImage(UIEdgeInsets.Zero,UIImageResizingMode.Tile);
    }

    private static bool IsInk(byte[] p,int i)
    {
        int r=p[i],g=p[i+1],b=p[i+2];
        var low=Math.Min(r,Math.Min(g,b));var high=Math.Max(r,Math.Max(g,b));
        return high<=26 // original dark glyph outline, not the brown meter frame
            || low>=140 // cream/white highlights
            || low>=65&&high-low<=10 // original steel/stamina shading
            || b>g+15 // blue mana and its blue-grey contour
            || g>r*1.2&&g>b*1.2 // green tool accent
            || r>=80&&g<40 || r>=150&&g<110&&r>g*1.5&&b<r*.8 // red heart
            || r>=190&&g>=145&&b<110; // gold experience/tool accents
    }

    public static UIImage ReturnArrow()
    {
        // Custom matching pixel artwork: left stem rises, the bent arrow points
        // RIGHT. The native canvas is24x20pt; no system-font arrow substitution.
        const int width=24,height=20;
        (double X,double Y)[] polygon=[(2,2),(6,2),(6,8),(12,8),(12,5),(19,10),(12,15),(12,12),(5,12),(2,10)];
        var ink=new bool[width*height];
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var inside=false;var px=(x+.5)*20/width;var py=(y+.5)*16/height;
            for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
            {
                var a=polygon[i];var b=polygon[j];
                if((a.Y>py)!=(b.Y>py)&&px<(b.X-a.X)*(py-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;
            }
            ink[y*width+x]=inside;
        }
        var pixels=new byte[width*height*4];
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            if(!ink[y*width+x])continue;
            var edge=false;
            for(var dy=-1;dy<=1;dy++)for(var dx=-1;dx<=1;dx++)
                if(x+dx<0||x+dx>=width||y+dy<0||y+dy>=height||!ink[(y+dy)*width+x+dx])edge=true;
            var i=(y*width+x)*4;pixels[i]=edge?(byte)74:(byte)246;
            pixels[i+1]=edge?(byte)43:(byte)222;pixels[i+2]=edge?(byte)13:(byte)158;pixels[i+3]=255;
        }
        return Image(pixels,ink,width,height,false);
    }

    private static byte[] Copy(Raster source,int x,int y,int width,int height)
    {
        var pixels=new byte[width*height*4];
        for(var row=0;row<height;row++)
            Buffer.BlockCopy(source.Rgba,((y+row)*source.Width+x)*4,pixels,row*width*4,width*4);
        return pixels;
    }

    private static void FillEnclosed(bool[] ink,int width,int height)
    {
        var outside=new bool[ink.Length];var pending=new Queue<int>();
        void Visit(int x,int y)
        {
            if(x<0||x>=width||y<0||y>=height)return;
            var i=y*width+x;if(ink[i]||outside[i])return;outside[i]=true;pending.Enqueue(i);
        }
        for(var x=0;x<width;x++){Visit(x,0);Visit(x,height-1);}
        for(var y=0;y<height;y++){Visit(0,y);Visit(width-1,y);}
        while(pending.TryDequeue(out var i))
        {var x=i%width;var y=i/width;Visit(x-1,y);Visit(x+1,y);Visit(x,y-1);Visit(x,y+1);}
        for(var i=0;i<ink.Length;i++)ink[i]|=!outside[i];
    }

    private static void KeepLargest(bool[] ink,int width,int height)
    {
        var seen=new bool[ink.Length];List<int> largest=[];
        for(var start=0;start<ink.Length;start++)
        {
            if(!ink[start]||seen[start])continue;
            List<int> component=[start];seen[start]=true;
            for(var n=0;n<component.Count;n++)
            {
                var x=component[n]%width;var y=component[n]/width;
                for(var dy=-1;dy<=1;dy++)for(var dx=-1;dx<=1;dx++)
                {
                    var nx=x+dx;var ny=y+dy;if(nx<0||nx>=width||ny<0||ny>=height)continue;
                    var i=ny*width+nx;if(!ink[i]||seen[i])continue;seen[i]=true;component.Add(i);
                }
            }
            if(component.Count>largest.Count)largest=component;
        }
        Array.Clear(ink);foreach(var i in largest)ink[i]=true;
    }

    private static UIImage Image(byte[] pixels,bool[] ink,int width,int height,bool trim,bool refineOutline=false,bool repairOutline=false)
    {
        var left=width;var top=height;var right=-1;var bottom=-1;
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var i=y*width+x;pixels[i*4+3]=ink[i]?(byte)255:(byte)0;
            if(!ink[i])continue;left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
        }
        if(trim&&right>=left)
        {
            var w=right-left+1;var h=bottom-top+1;var cropped=new byte[w*h*4];
            for(var y=0;y<h;y++)Buffer.BlockCopy(pixels,((top+y)*width+left)*4,cropped,y*w*4,w*4);
            pixels=cropped;width=w;height=h;
        }
        if(refineOutline)
        {
            // Keep every authored interior pixel/color. Only trim a ninth of a
            // boundary pixel at an exposed corner: much less rounding than Scale2x.
            var source=pixels;var w=width;var h=height;width*=3;height*=3;
            pixels=new byte[width*height*4];
            uint Pixel(int x,int y)=>x>=0&&y>=0&&x<w&&y<h&&source[(y*w+x)*4+3]!=0
                ?BitConverter.ToUInt32(source,(y*w+x)*4):0;
            bool Solid(int x,int y)=>Pixel(x,y)!=0;
            for(var y=0;y<h;y++)for(var x=0;x<w;x++)
            {
                if(!Solid(x,y))continue;
                for(var dy=0;dy<3;dy++)for(var dx=0;dx<3;dx++)
                {
                    var e=Pixel(x,y);var b=Pixel(x,y-1);var d=Pixel(x-1,y);
                    var f=Pixel(x+1,y);var g=Pixel(x,y+1);var color=e;
                    // Keep the dark authored contour intact. Only one ninth of
                    // a colored pixel changes at a matching diagonal junction.
                    var dark=(e&255)<=26&&((e>>8)&255)<=26&&((e>>16)&255)<=26;
                    if(!dark&&b!=g&&d!=f)
                    {
                        if(dx==0&&dy==0&&d==b)color=d;
                        if(dx==2&&dy==0&&b==f)color=f;
                        if(dx==0&&dy==2&&d==g)color=d;
                        if(dx==2&&dy==2&&g==f)color=f;
                    }
                    BitConverter.TryWriteBytes(pixels.AsSpan(((y*3+dy)*width+x*3+dx)*4,4),color);
                }
            }
        }
        if(repairOutline)
        {
            // The original sword reaches the bottom of its baked well without
            // a complete contour. Supply only missing subpixel outline, not a halo.
            var source=pixels;var w=width;var h=height;width+=2;height+=2;
            pixels=new byte[width*height*4];
            for(var y=0;y<h;y++)Buffer.BlockCopy(source,y*w*4,pixels,((y+1)*width+1)*4,w*4);
            var snapshot=(byte[])pixels.Clone();
            for(var y=1;y<height-1;y++)for(var x=1;x<width-1;x++)
            {
                var i=(y*width+x)*4;if(snapshot[i+3]==0)continue;
                if(snapshot[i]<=26&&snapshot[i+1]<=26&&snapshot[i+2]<=26)continue;
                foreach(var offset in (ReadOnlySpan<int>)[4,width*4])
                {
                    var n=i+offset;if(snapshot[n+3]!=0)continue;
                    pixels[n]=pixels[n+1]=pixels[n+2]=24;pixels[n+3]=255;
                }
            }
        }
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,pixels)));
        return UIImage.LoadFromData(data)!.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
    }
}

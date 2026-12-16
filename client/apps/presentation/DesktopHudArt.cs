using Endless.Apple.World;
using Foundation;
using UIKit;
using CoreGraphics;
using System.Runtime.CompilerServices;
namespace Endless.Apple.iOS;

internal sealed class DesktopHudArt(string root)
{
    private sealed record InkShape(int Pixels);
    private static readonly ConditionalWeakTable<UIImage,InkShape> navigationInk=new();
    public static CGSize NavigationSize(UIImage image,UIImage inventory)
    {
        // Match visible ink to the 32-point Inventory glyph, rather than sizing
        // transparent canvases equally. Preserve each original aspect ratio.
        var reference=navigationInk.GetValue(inventory,_=>new((int)(inventory.Size.Width*inventory.Size.Height))).Pixels;
        var pixels=navigationInk.GetValue(image,_=>new((int)(image.Size.Width*image.Size.Height))).Pixels;
        var scale=Math.Sqrt(reference*32.0*32/(inventory.Size.Width*inventory.Size.Width*Math.Max(1,pixels)));
        scale=Math.Min(scale,Math.Min(44/image.Size.Width,28/image.Size.Height));
        return new CGSize(image.Size.Width*scale,image.Size.Height*scale);
    }
    private EgfArchive? classicArchive,currentArchive;
    private EgfArchive archive=>classicArchive??=ClientAssets.For(root).Archive(DesktopLoginArt.ArchiveFolder+"/gfx002.egf");
    private EgfArchive current=>currentArchive??=ClientAssets.For(root).Archive("gfx/gfx002.egf");

    public UIImage Crop(int id,int x,int y,int width,int height,bool transparentBlack=false)
        =>Crop(archive.Bitmap(id),x,y,width,height,transparentBlack);
    public UIImage CropCurrent(int id,int x,int y,int width,int height)
        =>Crop(current.Bitmap(id),x,y,width,height,false);
    internal static UIImage Crop(Raster source,int x,int y,int width,int height,bool transparentBlack)
    {
        var rgba=new byte[width*height*4];
        for(int row=0;row<height;row++)Buffer.BlockCopy(source.Rgba,((y+row)*source.Width+x)*4,rgba,row*width*4,width*4);
        if(transparentBlack)for(var i=0;i<rgba.Length;i+=4)if(rgba[i]==0 && rgba[i+1]==0 && rgba[i+2]==0)rgba[i+3]=0;
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,rgba)));
        return UIImage.LoadFromData(data)!;
    }
    public UIImage StatsIcon() => InsetIcon(66,433,28,13);
    public UIImage QuestIcon() => CurrentGlyph(190,35,true); // gfx002/24 rolled journal.
    // Custom three-dot menu glyph, in the same pixel palette as the navigation artwork.
    public UIImage MoreIcon()
    {
        const int width=24,height=8;var pixels=new byte[width*height*4];
        foreach(var left in new[]{2,10,18})for(var y=2;y<6;y++)for(var x=left;x<left+4;x++)
        {
            var i=(y*width+x)*4;var edge=x==left || x==left+3 || y==2 || y==5;
            pixels[i]=edge?(byte)40:(byte)245;pixels[i+1]=edge?(byte)23:(byte)210;pixels[i+2]=edge?(byte)8:(byte)123;pixels[i+3]=255;
        }
        return GoldIcon(width,height,pixels,true);
    }
    public UIImage PlayersIcon() => CurrentGlyph(4,35,true); // gfx002/24 group of people.
    public UIImage MapIcon() => InsetIcon(69,353,24,13); // Classic house, including roof tip.
    public UIImage SkillsIcon() => InsetIcon(66,373,29,13); // Classic wizard, including hat and wand.
    public UIImage ChatIcon() => InsetIcon(66,414,28,12);
    public UIImage InventoryIcon() => InsetIcon(69,334,20,12);
    public UIImage StatIncrease(bool bright)
    {
        // MonoGame StatsPanel: classic gfx002/27, out (215,386,19,15),
        // over (234,386,19,15). Remove the wood and preserve shading/black
        // ink, adapting the fill to a stronger bronze/yellow flash.
        var source=archive.Bitmap(27);var pixels=new byte[11*7*4];
        for(var y=0;y<7;y++)for(var x=0;x<11;x++)
        {
            if(Math.Abs(x-5)>Math.Min(y,5))continue;
            var from=((390+y)*source.Width+(bright?238:219)+x)*4;var to=(y*11+x)*4;
            Buffer.BlockCopy(source.Rgba,from,pixels,to,4);pixels[to+3]=255;
            if(pixels[to]+pixels[to+1]+pixels[to+2]==0)continue;
            var light=(pixels[to]*299+pixels[to+1]*587+pixels[to+2]*114)/255000.0;
            var t=bright?Math.Clamp((light-.2)/.8,0,1):light;
            pixels[to]=(byte)Math.Round(bright?232+23*t:110+70*t);
            pixels[to+1]=(byte)Math.Round(bright?177+67*t:64+62*t);
            pixels[to+2]=(byte)Math.Round(bright?75+75*t:18+26*t);
        }
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(11,7,pixels)));
        return UIImage.LoadFromData(data)!;
    }
    // Original torso UI glyph, gfx002/17. Share Attack's extraction and palette.
    public UIImage PaperdollIcon() => CurrentActionGlyph(5,57,directionalLighting:true);
    public UIImage PostureIcon(bool standing) => standing?CurrentGlyph(159,35):CurrentGlyph(128,65);
    public UIImage AttackIcon() => CurrentActionGlyph(5,31);
    private UIImage CurrentActionGlyph(int x,int y,bool directionalLighting=false)
    {
        var source=current.Bitmap(17);const int width=16,height=16;var rgba=new byte[width*height*4];
        for(var row=0;row<height;row++)Buffer.BlockCopy(source.Rgba,((y+row)*source.Width+x)*4,rgba,row*width*4,width*4);
        var r=rgba[0];var g=rgba[1];var b=rgba[2];
        for(var i=0;i<rgba.Length;i+=4)
            if(Math.Abs(rgba[i]-r)<20 && Math.Abs(rgba[i+1]-g)<20 && Math.Abs(rgba[i+2]-b)<20)rgba[i+3]=0;
        if(!directionalLighting)return GoldIcon(width,height,rgba);
        ShadePaperdoll(rgba,width,height);
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,rgba)));
        return UIImage.LoadFromData(data)!;
    }

    // Original torso silhouette with flat, restrained upper-left lighting like Sit.
    // Solid ink regions only: no texture, gradients or glossy highlights.
    private static void ShadePaperdoll(byte[] pixels,int width,int height)
    {
        var source=(byte[])pixels.Clone();
        bool Visible(int x,int y)=>x>=0 && y>=0 && x<width && y<height && source[(y*width+x)*4+3]>0;
        bool Ink(int x,int y){if(!Visible(x,y))return true;var i=(y*width+x)*4;return source[i]+source[i+1]+source[i+2]<190;}
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var i=(y*width+x)*4;
            (int,int,int) tone;
            if(!Visible(x,y))continue;
            if(Ink(x,y))tone=(94,51,15);
            else
            {
                // A little light on the upper/left ink boundary, not a bevel
                // or an extruded dark side. Preserve the original alpha mask.
                var lit=Ink(x-1,y) || Ink(x,y-1);
                var shaded=Ink(x+1,y) || Ink(x,y+1);
                tone=lit?(235,199,116):shaded?(182,126,43):(205,153,66);
            }
            pixels[i]=(byte)tone.Item1;pixels[i+1]=(byte)tone.Item2;pixels[i+2]=(byte)tone.Item3;
        }
    }


    private UIImage CurrentGlyph(int x,int y,bool navigation=false)
        =>GoldIcon(23,25,CurrentGlyphPixels(x,y),navigation);

    private byte[] CurrentGlyphPixels(int x,int y)
    {
        var source=current.Bitmap(24);const int width=23,height=25;var pixels=new byte[width*height*4];
        for(var row=0;row<height;row++)Buffer.BlockCopy(source.Rgba,((y+row)*source.Width+x)*4,pixels,row*width*4,width*4);
        for(var i=0;i<pixels.Length;i+=4)
            if((pixels[i],pixels[i+1],pixels[i+2]) is (0x6a,0x5a,0x39) or (0x52,0x39,0x29)
                or (0x4a,0x31,0x29) or (0x08,0x08,0x08) or (0x62,0x52,0x39))pixels[i+3]=0;
        return pixels;
    }

    private UIImage InsetIcon(int left,int top,int width,int height)
    {
        var source=archive.Bitmap(1);
        var pixels=new byte[width*height*4];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            int from=((top+y)*source.Width+left+x)*4,to=(y*width+x)*4;
            Buffer.BlockCopy(source.Rgba,from,pixels,to,4);
            var r=pixels[to];var g=pixels[to+1];var b=pixels[to+2];
            // Classic plaque amber is background; black is the glyph's outline,
            // not the world-sprite transparency key. Preserve its full silhouette.
            pixels[to+3]=(byte)(Math.Abs(r-197)<28 && Math.Abs(g-139)<28 && Math.Abs(b-57)<28 ? 0 : 255);
        }
        return GoldIcon(width,height,pixels,true);
    }

    private static UIImage GoldIcon(int width,int height,byte[] pixels,bool navigation=false)
    {
        // Classic and current sheets have different gold/olive/grey ramps.
        // Keep the original alpha, dark ink and relative shading, but give all
        // action glyphs the same brown → gold → cream palette. This does not
        // recolor item art, status indicators, lettering or the decorative sword.
        static double Light(byte[] p,int i)=>(p[i]*299+p[i+1]*587+p[i+2]*114)/1000.0;
        var reference=pixels;
        var highlights=Enumerable.Range(0,reference.Length/4).Select(n=>n*4)
            .Where(i=>reference[i+3]>0 && Light(reference,i)>95).Select(i=>Light(reference,i)).Order().ToArray();
        var high=highlights.Length==0?200:Math.Max(125,highlights[(highlights.Length-1)*95/100]);
        for(var i=0;i<pixels.Length;i+=4)
        {
            if(pixels[i+3]==0)continue;
            var light=Light(pixels,i);
            (double R,double G,double B) low,top;double t;
            if(light<=95){low=(0,0,0);top=(94,51,15);t=light/95;}
            else
            {
                var gold=Math.Clamp((light-95)/(high-95),0,1);
                if(gold<.45){low=(144,85,19);top=(220,161,47);t=gold/.45;}
                else{low=(220,161,47);top=(255,226,139);t=(gold-.45)/.55;}
            }
            pixels[i]=(byte)Math.Round(low.R+(top.R-low.R)*t);
            pixels[i+1]=(byte)Math.Round(low.G+(top.G-low.G)*t);
            pixels[i+2]=(byte)Math.Round(low.B+(top.B-low.B)*t);
        }
        var count=0;
        if(navigation)
        {
            var left=width;var right=0;var top=height;var bottom=0;
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)
                if(pixels[(y*width+x)*4+3]>0){count++;left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
            if(count>0)
            {
                var w=right-left+1;var h=bottom-top+1;var trimmed=new byte[w*h*4];
                for(var y=0;y<h;y++)Buffer.BlockCopy(pixels,((top+y)*width+left)*4,trimmed,y*w*4,w*4);
                pixels=trimmed;width=w;height=h;
            }
        }
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,pixels)));
        var image=UIImage.LoadFromData(data)!;
        if(navigation)navigationInk.Add(image,new(count));
        return image;
    }

    // Share the same screw-free original wood plaque with login and forms.
    // Icon artwork and data typography remain independent of this surface.
    public UIImage Button() => new DesktopLoginArt(root).BlankPlaque();
    public UIImage ControlButton() => new DesktopLoginArt(root).BlankPlaque(control:true);
}

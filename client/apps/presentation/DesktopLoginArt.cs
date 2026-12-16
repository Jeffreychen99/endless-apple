using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopLoginArt(string root,string? archiveFolder=null)
{
#if MACCATALYST
    internal const string ArchiveFolder="gfx";
#else
    internal const string ArchiveFolder="classic";
#endif
    private readonly EgfArchive archive=ClientAssets.For(root).Archive((archiveFolder??ArchiveFolder)+"/gfx001.egf");
    public UIImage Crop(int graphic,int x,int y,int width,int height,bool transparentBlack=false)
    {
        var source=archive.Bitmap(graphic);
        if(x<0||y<0||width<1||height<1||x+width>source.Width||y+height>source.Height)
            throw new ArgumentOutOfRangeException(nameof(graphic));
        var pixels=new byte[width*height*4];
        for(var row=0;row<height;row++)
            Buffer.BlockCopy(source.Rgba,((y+row)*source.Width+x)*4,pixels,row*width*4,width*4);
        if(transparentBlack)
            for(int i=0;i<pixels.Length;i+=4)
                if((pixels[i]|pixels[i+1]|pixels[i+2])==0)pixels[i+3]=0;
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,pixels)));
        return UIImage.LoadFromData(data)!;
    }
    // Keep each platform's original palette; never recover wood from painted captions.
    // Broad classic panels use the quiet original HUD backing rather than repeating
    // the credential board's conspicuous knots and plank joins.
    private Raster WoodRaster(bool plaque)
    {
        if(!plaque&&(archiveFolder??ArchiveFolder)=="classic")
        {
            var hud=ClientAssets.For(root).Archive("classic/gfx002.egf").Bitmap(1);
            const int left=110,top=330,hudWidth=470,hudHeight=118;
            var hudPixels=new byte[hudWidth*hudHeight*4];
            for(var row=0;row<hudHeight;row++)
                Buffer.BlockCopy(hud.Rgba,((top+row)*hud.Width+left)*4,hudPixels,row*hudWidth*4,hudWidth*4);
            for(var alpha=3;alpha<hudPixels.Length;alpha+=4)hudPixels[alpha]=255;
            return PanelShade(new Raster(hudWidth,hudHeight,hudPixels));
        }
        var source=archive.Bitmap(23);
        var x0=plaque?50:16;var y0=plaque?63:36;
        var sampleWidth=plaque?140:258;var sampleHeight=plaque?22:72;
        var width=sampleWidth*2;var height=sampleHeight*2;var pixels=new byte[width*height*4];
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            // Mirrored boundaries join without a cut in the original grain.
            var sx=x<sampleWidth?x:width-1-x;var sy=y<sampleHeight?y:height-1-y;
            Buffer.BlockCopy(source.Rgba,((y0+sy)*source.Width+x0+sx)*4,pixels,(y*width+x)*4,4);
        }
        var raster=new Raster(width,height,pixels);
        return plaque?raster:PanelShade(raster);
    }
    private static Raster PanelShade(Raster raster)
    {
        for(var i=0;i<raster.Rgba.Length;i+=4)
            for(var c=0;c<3;c++)raster.Rgba[i+c]=(byte)Math.Round(raster.Rgba[i+c]*.92);
        return raster;
    }
    private static double MeanLight(Raster raster)
    {
        double sum=0;
        for(var i=0;i<raster.Rgba.Length;i+=4)sum+=.2126*raster.Rgba[i]+.7152*raster.Rgba[i+1]+.0722*raster.Rgba[i+2];
        return sum/(raster.Width*raster.Height);
    }
    private static UIImage Image(Raster raster)
    {
        using var data=NSData.FromArray(WorldRenderer.Png(raster));
        return UIImage.LoadFromData(data)!;
    }
    public UIImage WoodSurface()=>Image(WoodRaster(false));
    public UIImage WoodBoard()
    {
        using var image=WoodSurface();
        return image.CreateResizableImage(UIEdgeInsets.Zero,UIImageResizingMode.Tile);
    }
    // Outer safe-area surround is timber, distinct from the quiet HUD panel backing.
    public UIImage WoodSurround()
    {
        if((archiveFolder??ArchiveFolder)!="classic")return WoodBoard();
        var source=ClientAssets.For(root).Archive("classic/gfx002.egf").Bitmap(1);
        const int width=440,height=128;
        var rgba=new byte[width*height*4];
        // Stagger the original grain across the taller safe-area cap so its
        // eight-pixel motifs do not stack into artificial vertical seams.
        // Fixed phases keep this stable across redraws; source colors are untouched.
        for(var row=0;row<height;row++)
        {
            var band=row/8;var sourceRow=band%2==0?row%8:7-row%8;
            var phase=(band<8?band:15-band)*137;
            for(var x=0;x<width;x++)
                Buffer.BlockCopy(source.Rgba,(sourceRow*source.Width+100+(x+phase)%width)*4,
                    rgba,(row*width+x)*4,4);
        }
        for(var alpha=3;alpha<rgba.Length;alpha+=4)rgba[alpha]=255;
        using var image=Image(new Raster(width,height,rgba));
        return image.CreateResizableImage(UIEdgeInsets.Zero,UIImageResizingMode.Tile);
    }
    public UIImage CleanPanel()
    {
        // A full-size board keeps tall panels from stretching the original shallow
        // login bitmap. UIKit tiled cap images can omit their trailing rail; use
        // a complete canonical board with fixed ten-pixel perimeter instead.
        var source=archive.Bitmap(23);var wood=WoodRaster(false);
        const int width=384,height=512,edge=10;
        var pixels=new byte[width*height*4];
        for(var y=edge;y<height-edge;y++)for(var x=edge;x<width-edge;x++)
            Buffer.BlockCopy(wood.Rgba,(((y-edge)%wood.Height)*wood.Width+(x-edge)%wood.Width)*4,
                pixels,(y*width+x)*4,4);
        var rails=new WoodFrameTexture(source);
        void Place(Raster rail,int left,int top)
        {
            for(var row=0;row<rail.Height;row++)
                Buffer.BlockCopy(rail.Rgba,row*rail.Width*4,pixels,((top+row)*width+left)*4,rail.Width*4);
        }
        Place(rails.Rail(height,edge,true),0,0);
        Place(rails.Rail(height,edge,true,true,67),width-edge,0);
        Place(rails.Rail(width,edge,false),0,0);
        Place(rails.Rail(width,edge,false,true,83),0,height-edge);
        // Rectangular panel artwork is opaque, including original dark ink.
        for(var alpha=3;alpha<pixels.Length;alpha+=4)pixels[alpha]=255;
        using var image=Image(new Raster(width,height,pixels));
        return image.CreateResizableImage(new UIEdgeInsets(edge,edge,edge,edge),UIImageResizingMode.Stretch);
    }
    public UIImage CharacterPanel(int verticalPadding=0)
    {
        // Keep the authored card and wells at their original scale. Eight source
        // pixels become ten points at the usual 345pt card width; the portrait
        // reaches y=118, so its bottom rail retains the original four-pixel clearance.
        const int width=276,sourceHeight=123,edge=8,bottomEdge=4;
        var height=sourceHeight+2*verticalPadding;
        var source=archive.Bitmap(11);var pixels=new byte[width*height*4];
        var wood=WoodRaster(true);
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
            Buffer.BlockCopy(wood.Rgba,((y%wood.Height)*wood.Width+x%wood.Width)*4,pixels,(y*width+x)*4,4);
        // Move authored wells as a unit; only add timber above/below them.
        for(var row=edge;row<sourceHeight-bottomEdge;row++)
            Buffer.BlockCopy(source.Rgba,row*source.Width*4,pixels,((row+verticalPadding)*width)*4,width*4);
        var rails=new WoodFrameTexture(archive.Bitmap(23));
        void Place(Raster rail,int left,int top)
        {
            for(var row=0;row<rail.Height;row++)
                Buffer.BlockCopy(rail.Rgba,row*rail.Width*4,pixels,((top+row)*width+left)*4,rail.Width*4);
        }
        Place(rails.Rail(height,edge,true),0,0);
        Place(rails.Rail(height,edge,true,true,67),width-edge,0);
        Place(rails.Rail(width,edge,false),0,0);
        Place(rails.Rail(width,bottomEdge,false,true,83),0,height-bottomEdge);
        // Restore authored black well outlines instead of leaking the backdrop.
        for(var alpha=3;alpha<pixels.Length;alpha+=4)pixels[alpha]=255;
        return Image(new Raster(width,height,pixels));
    }
    private UIImage? actionPlaque,controlPlaque;
    public UIImage BlankPlaque(bool control=false)=>(control
        ?(controlPlaque??=CreateActionPlaque(true))
        :(actionPlaque??=CreateActionPlaque(false))).CreateResizableImage(
        new UIEdgeInsets(3,3,3,3),UIImageResizingMode.Stretch);
    private UIImage CreateActionPlaque(bool control)
    {
        var wood=WoodRaster(true);var source=archive.Bitmap(23);
        // Compare actual materials: button faces must be brighter than panel backing.
        var faceScale=Math.Max(1.06,MeanLight(WoodRaster(false))*1.12/Math.Max(1,MeanLight(wood)));
        // A tall control gets a tall source face so the grain is not pulled into vertical bands.
        var width=control?146:wood.Width+6;var height=control?146:wood.Height+6;var pixels=new byte[width*height*4];
        var ink=0;var highlight=(source.Width+20)*4;
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var target=(y*width+x)*4;
            // Small symmetric clipped corners, not large clipped button ends.
            if((x<2||x>=width-2)&&(y<2||y>=height-2)&&
                Math.Min(x,width-1-x)+Math.Min(y,height-1-y)<2)continue;
            var from=((Math.Max(0,y-3)%wood.Height)*wood.Width+Math.Max(0,x-3)%wood.Width)*4;
            var edge=Math.Min(Math.Min(x,width-1-x),Math.Min(y,height-1-y));
            for(var c=0;c<3;c++)
            {
                var value=wood.Rgba[from+c];
                pixels[target+c]=edge switch
                {
                    0=>source.Rgba[ink+c],
                    1 when x<2||y<2=>source.Rgba[highlight+c],
                    1=>(byte)Math.Round(value*.48),
                    2=>(byte)Math.Clamp(Math.Round(value*(x<3||y<3?1.12:.75)),0,255),
                    // Preserve grain and hue while lifting the face above the surrounding panel.
                    _=>(byte)Math.Clamp(Math.Round(value*faceScale),0,255)
                };
            }
            pixels[target+3]=255;
        }
        return Image(new Raster(width,height,pixels));
    }

    public UIImage Lettering(int graphic,int x,int y,int width,int height)
    {
        var source=archive.Bitmap(graphic);var pixels=new byte[width*height*4];
        for(int row=0;row<height;row++)for(int col=0;col<width;col++)
        {
            var src=((row+y)*source.Width+col+x)*4;var dst=(row*width+col)*4;
            var r=source.Rgba[src];var g=source.Rgba[src+1];var b=source.Rgba[src+2];
            // Classic caption is cream with near-black edging; discard its brown board.
            if((r>170&&g>150&&b>105)||(r<38&&g<38&&b<38))
                Buffer.BlockCopy(source.Rgba,src,pixels,dst,4);
        }
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,pixels)));
        return UIImage.LoadFromData(data)!;
    }
    public void Button(UIButton button,int graphic,int row,int width,int height)
    {
        var caption=(graphic,row) switch
        {
            (13,0)=>"Create Account",(13,1)=>"Play Game",(13,2)=>"View Credits",(13,3)=>"Exit Game",
            (14,0)=>"Create Character",(14,1)=>"Delete Character",(14,2)=>"Connect",(14,3)=>"Password",
            (15,1)=>"Cancel",(15,2)=>"Login",(15,3)=>"Delete",(15,5)=>"Log out",
            _=>null
        };
        if(caption is not null)
        {
            button.SetImage(null,UIControlState.Normal);button.SetImage(null,UIControlState.Highlighted);
            button.SetBackgroundImage(BlankPlaque(),UIControlState.Normal);
            button.SetBackgroundImage(null,UIControlState.Highlighted);
            button.ContentEdgeInsets=new UIEdgeInsets(0,10,0,10);
            button.SetTitle(caption,UIControlState.Normal);EoTypography.StyleAction(button,18);
            return;
        }
        button.SetTitle(null,UIControlState.Normal);button.SetAttributedTitle(null,UIControlState.Normal);
        // Keep bitmap lettering at its original aspect ratio; stretching the
        // background image distorted Connect/Credits across the phone width.
        button.SetBackgroundImage(null,UIControlState.Normal);
        button.SetBackgroundImage(null,UIControlState.Highlighted);
        button.SetImage(Crop(graphic,0,row*height,width,height).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal),UIControlState.Normal);
        button.SetImage(Crop(graphic,width,row*height,width,height).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal),UIControlState.Highlighted);
        if(button.ImageView is {} image){image.ContentMode=UIViewContentMode.ScaleAspectFit;image.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;image.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;}
        button.ImageView?.Layer.SetNeedsDisplay();
    }
}

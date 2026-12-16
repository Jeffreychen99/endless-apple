using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Original fine-grained rails, with grain following the length of each board.</summary>
internal sealed class WoodFrameTexture(Raster source)
{
    // A blank section of the original credential frame: no text, hardware or joins.
    // Original grain supplies the face; narrow warm boundaries standardize its shallow bevel.
    public Raster Rail(int length,int thickness,bool vertical,bool reverseBevel=false,int phase=0)
    {
        if(length<1||thickness<1)throw new ArgumentOutOfRangeException(nameof(length));
        var width=vertical?thickness:length;var height=vertical?length:thickness;
        var pixels=new byte[width*height*4];
        for(var along=0;along<length;along++)for(var across=0;across<thickness;across++)
        {
            var position=along+phase;
            var folded=((position%280)+280)%280;
            var sx=50+(folded<140?folded:279-folded);
            var depth=reverseBevel?thickness-1-across:across;
            var sy=thickness==1?4:(int)Math.Round(depth*9d/(thickness-1));
            var x=vertical?across:along;var y=vertical?along:across;
            var target=(y*width+x)*4;
            // Keep the clean grain continuous: inserting a source seam here
            // creates repeated dark cuts that read as gaps in the finished rail.
            Buffer.BlockCopy(source.Rgba,(sy*source.Width+sx)*4,pixels,target,4);
            // EGF black is transparent for sprites; solid timber is always opaque.
            pixels[target+3]=255;
            // The authored pale edge is too bright when repeated around a whole
            // panel. Use its wood color for a thin warm outline and shallow bevel.
            var factor=depth==0||depth==thickness-1 ? .46 :
                depth==1 ? 1.08 : depth==thickness-2 ? .72 : 1;
            if(factor!=1)
                for(var c=0;c<3;c++)
                    pixels[target+c]=(byte)Math.Clamp(Math.Round(source.Rgba[(4*source.Width+sx)*4+c]*factor),0,255);
        }
        return new Raster(width,height,pixels);
    }
}

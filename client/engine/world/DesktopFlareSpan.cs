namespace Endless.Apple.World;

/// <summary>Official22 / 5c2eec / 5c1ec8: one scanline, never a radial glow.</summary>
internal static class DesktopFlareSpan
{
    internal const int MaximumWidth=1018; // Native byte255 size, without radial quality clamping.
    internal static byte Strength(int strength,int distance)
    {
        // Native first stores0.2×(5-distance) as float, then multiplies in x87.
        var fade=distance switch{0=>1f,1=>.8f,2=>.6f,3=>.4f,4=>.2f,_=>1f};
        return unchecked((byte)(int)(strength*(double)fade));
    }
    internal static void Prepare(Span<byte> alpha,byte strength,ref DesktopEffectRandom random)
    {
        var half=alpha.Length/2;var intensity=(int)(strength*2.5);
        for(var x=0;x<alpha.Length;x++)
        {
            var ratio=half==0?0:(float)(half-Math.Abs(half-x))/half;
            var amount=(int)(intensity*(double)ratio);var skip=random.Next()%3==0;
            alpha[x]=Math.Abs(half-x)<10 || skip || amount is <=0 or >=255? (byte)0:(byte)amount;
        }
    }
    internal static void Blend(Raster target,int left,int top,ReadOnlySpan<byte> alpha,byte red,byte green,byte blue,double scale)
        =>DesktopEffectPlane.Blend(target,left,top,alpha.Length,1,alpha,red,green,blue,scale);
}

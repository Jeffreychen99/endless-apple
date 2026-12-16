namespace Endless.Apple.World;

/// <summary>Native40/41 texture at7fd518 and its cropped transpose in5c63c0.</summary>
internal sealed class DesktopBeamTexture
{
    internal const int SourceWidth=211,SourceHeight=359;
    private readonly byte[] values;
    private DesktopBeamTexture(byte[] values)=>this.values=values;
    internal static DesktopBeamTexture? Load(string? root)
    {
        var data=DesktopShaderData.Load(root,"recharged-beams.bin","EOBM"u8,SourceWidth,SourceHeight,SourceHeight);
        return data is null?null:new(data);
    }
    internal static (int Width,int Height) Size(bool rotated)=>rotated?(SourceHeight/2,SourceWidth):(SourceWidth,SourceHeight);
    internal void Prepare(Span<byte> alpha,byte strength,bool rotated,ref DesktopEffectRandom random)
    {
        var (width,height)=Size(rotated);
        if(alpha.Length!=width*height)throw new ArgumentException("Invalid native beam plane.");
        var multiplier=(float)(.01*strength);
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var amount=(int)(values[DesktopShaderData.HeaderLength+(rotated?x*SourceWidth+y:y*SourceWidth+x)]*(double)multiplier);
            if(random.Next()%5==0)amount=amount*3/5;
            alpha[y*width+x]=amount is >0 and <255?(byte)amount:(byte)0;
        }
    }
}

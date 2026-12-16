namespace Endless.Apple.World;

/// <summary>Original5c234c scanlines and5c023c kind13 star-mask edits.</summary>
internal static class DesktopMapGlowAccents
{
    internal static bool Required(int kind)=>kind is 11 or 12 or 13 || DesktopGlowParticles.Required(kind);
    internal static byte Scanline(byte value,int x,int half,int trim,uint gate,uint boost,uint gap,uint trimNoise,uint edgeNoise)
    {
        if(trim!=0 && gate%3==0)return value;
        var amount=Math.Min(255,value+(int)(boost%20)+20);
        var centerGap=20+(int)(gap%22);
        var edge=trim+(trim==0?0:(int)(trimNoise%(uint)trim))+(int)(edgeNoise%20);
        return x<edge || x>half*2-edge || x>half-centerGap && x<half+centerGap?value:(byte)amount;
    }
    internal static void Apply(int kind,int diameter,Span<byte> alpha,ref DesktopEffectRandom random)
    {
        if(alpha.Length!=diameter*diameter)throw new ArgumentException("Invalid glow mask.");
        if(diameter==0)return;
        var half=diameter/2;
        if(kind is 11 or 12)
        {
            for(var line=0;line<2;line++)
            {
                var y=half-line*2;if(y<0)continue;var trim=line==0?0:10;
                for(var x=0;x<diameter;x++)
                {
                    var gate=trim==0?1u:random.Next();if(trim!=0 && gate%3==0)continue;
                    var boost=random.Next();var gap=random.Next();var trimNoise=trim==0?0u:random.Next();var edge=random.Next();
                    var at=y*diameter+x;alpha[at]=Scanline(alpha[at],x,half,trim,gate,boost,gap,trimNoise,edge);
                }
            }
        }
        else if(kind==13)
        {
            var count=random.Next()%4;var range=(diameter-6)/2;
            for(var i=0;i<count;i++)
            {
                var x=half-(diameter-6)/4+(range==0?0:(int)random.Next()%range);
                var y=half-(range==0?0:(int)random.Next()%range);var arm=1+(int)(random.Next()%3);
                var center=DesktopGlowPlane.Read(alpha,diameter,x,y);
                center=unchecked((byte)(int)(center*(double)4.5f));
                var rays=unchecked((byte)DesktopGlowArithmetic.FourteenFifths(center));
                DesktopGlowPlane.Write(alpha,diameter,x,y,center);DesktopGlowPlane.Write(alpha,diameter,x-arm,y,rays);DesktopGlowPlane.Write(alpha,diameter,x+arm,y,rays);
                DesktopGlowPlane.Write(alpha,diameter,x,y-arm,rays);DesktopGlowPlane.Write(alpha,diameter,x,y+arm,rays);
            }
        }
    }
}

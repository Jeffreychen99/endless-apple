using Endless.Apple.World;
using System.Numerics;
internal static class DesktopMapGlowAccentTests
{
    internal static int Run()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var random=new DesktopEffectRandom(1UL<<32);
        foreach(var expected in new uint[]{20021,400840787,93931563,666915769})Check(random.Next()==expected,"original visual random sequence");
        foreach(var seed in new ulong[]{0,1,0xffffffff,0xffffffffffffffff,0xdeadbeef01234567})
        {
            random=new(seed);var lo=(uint)seed;var hi=(uint)(seed>>32);
            for(var i=0;i<8;i++)
            {
                var product=(ulong)lo*0x4e35;var low=(uint)product;
                hi=unchecked((uint)(product>>32)+lo*0x15a+hi*0x4e35+(low==uint.MaxValue?1u:0u));lo=unchecked(low+1);
                Check(random.Next()==(hi&0x7fffffff),"64-bit visual generator preserves literal low/high carry arithmetic");
            }
        }
        Check(DesktopMapGlowAccents.Scanline(100,20,50,0,0,10,0,0,0)==130,"center scanline boosts its outer wing");
        Check(DesktopMapGlowAccents.Scanline(100,31,50,0,0,10,0,0,0)==100,"scanline preserves the central gap");
        Check(DesktopMapGlowAccents.Scanline(100,30,50,0,0,10,0,0,0)==130,"central-gap boundary is exclusive");
        Check(DesktopMapGlowAccents.Scanline(100,20,50,10,0,10,0,0,0)==100,"upper scanline has one-in-three omission");
        Check(DesktopMapGlowAccents.Scanline(240,20,50,0,0,19,0,0,0)==255,"scanline saturates at excluded alpha255 rather than wrapping");
        Check(DesktopMapGlowAccents.Scanline(100,0,50,0,0,10,0,0,19)==100,"scanline keeps its random outer margin");
        foreach(var factor in new[]{.7,2.8})
        {
            var bits=unchecked((ulong)BitConverter.DoubleToInt64Bits(factor));
            var fraction=(bits&0xfffffffffffffUL)|0x10000000000000UL;
            var exponent=(int)((bits>>52)&0x7ff)-1023-52;
            for(var value=0;value<256;value++)
            {
                var exact=(int)((new BigInteger(fraction)*value)>>-exponent);
                Check((factor<1?DesktopGlowArithmetic.SevenTenths((byte)value):DesktopGlowArithmetic.FourteenFifths((byte)value))==exact,
                    "extended byte product matches an independent binary64 fraction");
            }
        }
        var alpha=new byte[100*100];alpha[8*100+45]=200;random=new(1UL<<32);
        DesktopMapGlowAccents.Apply(13,100,alpha,ref random);
        Check(alpha[8*100+45]==132 && alpha[8*100+43]==113 && alpha[8*100+47]==113 && alpha[6*100+45]==113 && alpha[10*100+45]==113 && alpha.Count(static a=>a!=0)==5,
            "one original star wraps its4.5 center boost before its2.8 rays");
        Array.Clear(alpha);alpha[8*100+45]=115;random=new(1UL<<32);DesktopMapGlowAccents.Apply(13,100,alpha,ref random);
        Check(alpha[8*100+45]==5 && alpha[8*100+43]==13,"star rays retain extended2.8 multiplication through truncation");
        var mask=DesktopGlowMask.Get(100,0);var original=mask.Alpha.ToArray();original.CopyTo(alpha,0);random=new(1UL<<32);
        DesktopMapGlowAccents.Apply(11,100,alpha,ref random);
        Check(alpha.Any(static a=>a>0) && mask.Alpha.Span.SequenceEqual(original),"scanline accents can show with zero radial strength without mutating the shared gradient");
        foreach(var scale in new[]{1.0,.75,1.5})
        {
            const int w=111,h=101;var pixels=Enumerable.Range(0,w*h*4).Select(i=>(byte)(i*11)).ToArray();var expected=(byte[])pixels.Clone();
            var left=w/2.0+(4-w/2.0)*scale;var top=h/2.0+(2-h/2.0)*scale;
            for(var y=0;y<h;y++)for(var x=0;x<w;x++)
            {
                var sx=(int)Math.Floor((x+.5-left)/scale);var sy=(int)Math.Floor((y+.5-top)/scale);
                if(sx<0 || sy<0 || sx>=100 || sy>=100)continue;var amount=alpha[sy*100+sx];if(amount is 0 or 255)continue;
                for(var c=0;c<3;c++){var at=(y*w+x)*4+c;var color=c==0?231:c==1?17:93;expected[at]=(byte)(expected[at]+((color-expected[at])*amount>>8));}
            }
            mask.BlendWithAlpha(new(w,h,pixels),4,2,231,17,93,alpha,scale);
            Check(pixels.AsSpan().SequenceEqual(expected),"modified glow alpha retains nearest sampling, clipping and destination alpha");
        }
        return checks;
    }
}

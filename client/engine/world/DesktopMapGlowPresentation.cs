namespace Endless.Apple.World;

/// <summary>Radial-glow operands from5c023c; alpha accents are composed separately.</summary>
internal static class DesktopMapGlowPresentation
{
    internal static int Diameter(int kind,int size,bool alternate)
    {
        var diameter=DesktopEffectEmission.Diameter(size);
        return kind==12 && alternate && diameter>10?diameter-10:diameter;
    }
    internal static byte Strength(int kind,int strength,int noise,bool alternate,int pulseFrame,uint random)
    {
        var value=unchecked((byte)(strength+noise+(alternate?1:0)));
        var pulse=Math.Abs(pulseFrame-4)*.25f;
        switch(kind)
        {
            case 12:
                var half=value/2;
                if(half>0)value=unchecked((byte)(value-random%(uint)half));
                break;
            case 15:value=unchecked((byte)(int)(value*(double)pulse));break;
            case 17:
                if(alternate)value=unchecked((byte)DesktopGlowArithmetic.SevenTenths(value));
                else if(random%6==0)value=unchecked((byte)(int)(value*.5f));
                break;
            case 18:
                value=unchecked((byte)(int)(value*.5f));
                value=unchecked((byte)(int)(value*(double)pulse*.5f+value));
                break;
        }
        return DesktopEffectEmission.AdjustQuality(value);
    }
}

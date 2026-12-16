namespace Endless.Apple.World;

/// <summary>Attached kind10 setup in5c14c8/5c023c, using default GfxEffects=3.</summary>
internal static class DesktopEffectEmission
{
    internal const int DefaultQuality=3;
    internal static int UnclampedDiameter(int size)
    {
        size=unchecked((byte)size);
        return size<=10?size*10:(size*150-1500)/40+100;
    }
    internal static int Diameter(int size,int quality=DefaultQuality)
        =>Math.Min(UnclampedDiameter(size),quality<3?170:quality==3?220:250);
    internal static byte Strength(int strength,int attachedNoise,int shaderNoise,bool alternate,int quality=DefaultQuality)
    {
        var value=unchecked((byte)(strength+attachedNoise+shaderNoise+(alternate?1:0)));
        return AdjustQuality(value,quality);
    }
    internal static byte AdjustQuality(byte value,int quality=DefaultQuality)
        // Float0.8 at5c0e20, extended multiplication then truncation62cc14.
        =>quality<4?unchecked((byte)(int)(value*(double)0.8f)):value;
    internal static byte DistanceStrength(int strength,int distance,bool alternate,uint noise)
    {
        var value=unchecked((byte)(strength+noise%2+(alternate?1:0)));
        var fade=(float)(1-.05*distance);
        return unchecked((byte)(int)(value*(double)fade));
    }
}

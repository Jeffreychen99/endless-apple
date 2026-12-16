namespace Endless.Apple.Protocol;

/// <summary>Current4598ec/40c3c1: sparse positive tile displacement, not a flash.</summary>
public sealed record SceneScreenDistortion(int Intensity,int Ticks,long StartedMilliseconds)
{
    public (int X,int Y) Offset(int x,int y,int layer,long now)
    {
        if(now<StartedMilliseconds || (now-StartedMilliseconds)/100>=Math.Clamp(Ticks,5,50))return default;
        // Keep the original one-in-three sampling and intensity range. Stable
        // spatial/time hashing is a mobile replacement for the desktop RNG.
        var sample=unchecked((uint)StartedMilliseconds+(uint)((now-StartedMilliseconds)/100)*0x9e3779b9u
            +(uint)x*0x85ebca6bu+(uint)y*0xc2b2ae35u+(uint)layer*0x27d4eb2fu);
        sample^=sample>>16;sample*=0x7feb352du;sample^=sample>>15;
        if(sample%3!=0)return default;
        var amplitude=(uint)(Math.Clamp(Intensity,1,4)+2);
        return ((int)((sample>>3)%amplitude),(int)((sample>>17)%amplitude));
    }
}

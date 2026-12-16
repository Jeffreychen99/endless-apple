namespace Endless.Apple.World;

/// <summary>Shared per-viewport blend operands from official40bfed–40c0d1.</summary>
internal sealed class DesktopSceneryBlendClock
{
    private static readonly Func<int,int> defaultRandom=Random.Shared.Next;
    internal bool Alternate {get;private set;}
    private byte fast,slow;
    private bool fastFalling,slowFalling;
    private int steadyRandom=100,flickerRandom=100;
    internal void Advance(Func<int,int>? random=null)
    {
        random??=defaultRandom;Alternate=!Alternate;
        fast=unchecked((byte)(fast+(fastFalling?-8:8)));
        if(fastFalling){if(fast<21)fastFalling=false;}else if(fast>99)fastFalling=true;
        slow=unchecked((byte)(slow+(slowFalling?-3:3)));
        if(slowFalling){if(slow==0)slowFalling=false;}else if(slow>59)slowFalling=true;
        steadyRandom=80+random(21);
        flickerRandom=50+random(51);
        if(random(3)==0)flickerRandom=0;
    }
    internal int Percent(int style)=>(style%6) switch
    {2=>steadyRandom,3=>flickerRandom,4=>fast,5=>slow,_=>100};
}

namespace Endless.Apple.Protocol;

/// <summary>Server-confirmed fishing posture and the original catch/reel animation event.</summary>
public sealed record WorldFishing(int Event,long StartedMilliseconds,int ItemId=0,int Lift=0)
{
    public long TickAt(long now)=>now<StartedMilliseconds?0:now/100-StartedMilliseconds/100;
    public int CurrentEvent(long now)=>Event switch
    {
        1 when TickAt(now)>=21=>0,
        3 when TickAt(now)>=34=>0,
        _=>Event
    };
}
public sealed record WorldFishingCatch(ItemDescriptor Item,int Amount,int Weight);

public sealed partial class RechargedSession
{
    // Current4ff654: raw1/62, const1 followed by standing X/Y.
    internal byte[] StartFishing(int x,int y)
    {
        if(x is <0 or >249 || y is <0 or >249)throw new ArgumentOutOfRangeException();
        return Packet(1,238,[..EoWire.Number(1,1),..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }
    // Current4e5900→4ff298: raw36/62, char1.
    internal byte[] ReelFishing()=>Packet(46,238,EoWire.Number(1,1));
}

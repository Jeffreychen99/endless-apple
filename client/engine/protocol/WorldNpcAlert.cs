namespace Endless.Apple.Protocol;

/// <summary>Short-lived overhead alert from Windows raw 52/46.</summary>
public readonly record struct WorldNpcAlert(int Kind,long StartedMilliseconds)
{
    internal const byte DomainAction=253;
    private const int DurationTicks=6;
    public bool Active(long now)=>now>=StartedMilliseconds && now<ExpiresMilliseconds;
    public long ExpiresMilliseconds=>RechargedWorldState.ActorTickDeadline(StartedMilliseconds,DurationTicks*RechargedWorldState.ActorTickMilliseconds);
    public int? FrameAt(long now)
    {
        if(!Active(now))return null;
        var ticks=(int)(now/RechargedWorldState.ActorTickMilliseconds-StartedMilliseconds/RechargedWorldState.ActorTickMilliseconds);
        return ticks==0?null:2*Kind+2+(DurationTicks-ticks)%2;
    }
}

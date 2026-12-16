namespace Endless.Apple.Protocol;

/// <summary>A continuous manual push against one stationary player, never a collision exemption.</summary>
internal sealed class PlayerGhosting
{
    // Conservative monotonic mobile hold, adapted from classic GhostTime=5s.
    internal const int HoldMilliseconds=5000;
    private (int Scene,int X,int Y,int Target,int TargetX,int TargetY,int Direction,long Presence)? target;
    private long started,last;
    private bool noticed;
    public bool NoticeDue {get;private set;}
    public bool Push(int scene,int x,int y,int id,int tx,int ty,int direction,long now,long presence=0)
    {
        var next=(scene,x,y,id,tx,ty,direction,presence);
        if(target!=next || now<last || now-last>500){target=next;started=now;noticed=false;}
        last=now;
        NoticeDue=!noticed && now-started>=400;
        noticed|=NoticeDue;
        return now-started>=HoldMilliseconds;
    }
    public int? TargetId=>target?.Target;
    public bool IsCurrent(int scene,int x,int y,int id,int tx,int ty,long presence)=>target is {} held
        && (held.Scene,held.X,held.Y,held.Target,held.TargetX,held.TargetY,held.Presence)==(scene,x,y,id,tx,ty,presence);
    public void Clear(){target=null;started=last=0;noticed=NoticeDue=false;}
}

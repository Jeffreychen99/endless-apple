namespace Endless.Apple.Protocol;

public enum HarvestPhase { Idle, WaitingForChallenge, Harvesting, AwaitingReward }

/// <summary>One explicit gathering attempt, scoped to the attacker's position and scene.</summary>
public sealed class WorldHarvest
{
    private sealed record Attempt(int Resource,int X,int Y,int Direction,int Scene,int Challenge,long Due,bool Send,bool ReceivedChallenge=false,bool Collection=false);
    // Official 0.4.58: 5 ms multimedia timer (0x4071c4), gathering every
    // 20 callbacks (0x40b4ab): each of the 10/20 gathering ticks is 100 ms.
    private Attempt? pending;
    public event Action<string,int>? Diagnostic;
    public bool Pending => pending is not null;
    // A spinner may show this phase; none of these states implies an item award.
    public HarvestPhase Phase => pending is not {} p?HarvestPhase.Idle:
        !p.ReceivedChallenge && p.Collection?HarvestPhase.WaitingForChallenge:
        p.Send?HarvestPhase.Harvesting:HarvestPhase.AwaitingReward;
    // Transport receipt only; it never implies server acceptance or a reward.
    internal void ReplyWritten(int resource)=>Diagnostic?.Invoke("reply-written",resource);
    public bool AwaitingChallengeReply => pending is {ReceivedChallenge: true};
    public void Cancel()
    {
        if(pending is {} p)Diagnostic?.Invoke("cancelled",p.Resource);
        pending=null;
    }
    public void Begin(int resource,WorldActor actor,int scene,long now)
    {
        if(resource is <0 or >252)throw new ArgumentOutOfRangeException(nameof(resource));
        pending=new(resource,actor.X,actor.Y,actor.Direction,scene,0,now+1000,true);
    }
    public void BeginCollection(int resource,WorldActor actor,int scene,long now)
    {
        if(resource is <0 or >252)throw new ArgumentOutOfRangeException(nameof(resource));
        // Hand collection first sends17/60 and waits for the server challenge.
        // It never schedules the tool swing's challenge-zero request.
        pending=new(resource,actor.X,actor.Y,actor.Direction,scene,0,now+10000,false,Collection:true);
    }
    public bool IsPending(int resource,int scene)=>pending is {} p && p.Resource==resource && p.Scene==scene;
    public bool IsCollection(int resource)=>pending is {Collection:true} p && p.Resource==resource;
    public bool Apply(ReadOnlySpan<byte> packet,long now)
    {
        if(packet.Length<2 || packet[1]!=237)return false;
        if(packet[0]==21)
        {
            // Current 0x52249a..0x522682: challenge int and resource char; waits 20 ticks.
            if(packet.Length!=7)throw new InvalidDataException("Invalid gathering challenge.");
            var challenge=EoWire.Number(packet.Slice(2,4));var resource=EoWire.Number(packet.Slice(6,1));
            if(pending is {} p && p.Resource==resource)
            {pending=p with {Challenge=challenge,Due=now+2000,Send=true,ReceivedChallenge=true};Diagnostic?.Invoke("challenge",resource);}
            return true;
        }
        if(packet[0]==46){Cancel();return true;}
        return false;
    }
    // The server can face a hand collector toward the node before its challenge.
    // Explicit movement/facing commands still cancel through the session input path.
    public (int Challenge,int Resource)? TakeDue(WorldActor? actor,int scene,long now)
    {
        if(pending is not {} p)return null;
        if(actor is null || actor.Hp<=0 || actor.X!=p.X || actor.Y!=p.Y || (!p.Collection && actor.Direction!=p.Direction) || scene!=p.Scene)
        {Diagnostic?.Invoke(actor is null?"actor-missing":scene!=p.Scene?"scene-changed":actor.X!=p.X || actor.Y!=p.Y?"position-changed":"actor-state-changed",p.Resource);Cancel();return null;}
        if(now<p.Due)return null;
        if(!p.Send){Diagnostic?.Invoke(p.ReceivedChallenge?"reward-timeout":"challenge-timeout",p.Resource);Cancel();return null;}
        pending=p with {Send=false,Due=now+4000};
        Diagnostic?.Invoke("reply-prepared",p.Resource);
        return (p.Challenge,p.Resource);
    }
}

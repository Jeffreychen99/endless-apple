using Endless.Apple.Protocol;

namespace Endless.Apple.Playtest;

/// <summary>Recent damage invalidates local rest safety even without a visible attacker.</summary>
public sealed class PlaytestDamageArea
{
    private (int Map,int Scene,int X,int Y,long At,int? Source)? last;

    // Only an exact, recent server hit may shorten this guard. A simultaneous
    // loss from a trap or another creature must remain unexplained.
    public static int? Source(IReadOnlyList<CombatHit> hits,int loss,long now,CombatHit? previous=null)
        =>Identify(hits,loss,now,previous).Source;

    private static (int? Source,string Cause) Identify(IReadOnlyList<CombatHit> hits,int loss,long now,CombatHit? previous)
    {
        if(hits.Count==0 || ReferenceEquals(hits[^1],previous))return (null,"no-new-hit");
        var hit=hits[^1];
        if(now<hit.StartedMilliseconds || now-hit.StartedMilliseconds>500)return (null,"stale-hit");
        for(var i=hits.Count-2;i>=0 && !ReferenceEquals(hits[i],previous);i--)
            if(hits[i].Damage>0 && now-hits[i].StartedMilliseconds<=500)return (null,"multiple-hits");
        if(hit.Damage!=loss)return (null,"damage-mismatch");
        return (hit.NpcSourceId,hit.NpcSourceId is null?"unsourced-hit":"different-attacker");
    }

    private string reason="unknown-hit";
    public string GuardReason(int x,int y)=>last is {} hit && (hit.X,hit.Y)!=(x,y)?"different-tile":reason;

    public void ObserveLoss(int map,int scene,int x,int y,long now,IReadOnlyList<CombatHit> hits,int loss,CombatHit? previous,
        CombatHit? beforeVitals=null)
    {
        var (source,cause)=Identify(hits,loss,now,previous);
        // At a stationary hold the absolute HP packet can immediately
        // reconcile a quarter of the displayed hit (within one HP). Preserve
        // only an already known single source, never infer a new one.
        if(beforeVitals is {NpcSourceId:int npc} hit && ReferenceEquals(hit,previous)
            && hits.Count>0 && ReferenceEquals(hits[^1],hit))
        {
            if(loss<=0 || 4L*loss-hit.Damage is <0 or >4)cause="vitals-mismatch";
            else if(now-hit.StartedMilliseconds is <0 or >50)cause="late-vitals";
            else if(last is {} prior && prior.Source==npc && prior.At>=hit.StartedMilliseconds
                && (prior.Map,prior.Scene,prior.X,prior.Y)==(map,scene,x,y))
                (source,cause)=(npc,"different-attacker");
            else cause="mixed-damage";
        }
        Observe(map,scene,x,y,now,source);
        reason=source is not null && last?.Source is null?"mixed-damage":cause;
    }

    public void Observe(int map,int scene,int x,int y,long now,int? source=null)
    {
        if(Contains(map,scene,x,y,now) && last?.Source!=source)source=null;
        reason=source is null?"unknown-hit":"different-attacker";
        last=(map,scene,x,y,now,source);
    }

    public bool ConfirmHeldKill(int map,int scene,int x,int y,int target,long now)
    {
        if(last is not {} hit || hit.Source!=target || (hit.X,hit.Y)!=(x,y)
            || !Contains(map,scene,x,y,now))return false;
        last=null;
        return true;
    }

    public bool Contains(int map,int scene,int x,int y,long now)
        =>last is {} hit && hit.Map==map && hit.Scene==scene && now>=hit.At && now-hit.At<=15000
            && Math.Abs(x-hit.X)+Math.Abs(y-hit.Y)<=4;
}

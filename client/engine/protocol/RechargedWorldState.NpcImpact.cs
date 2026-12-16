namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly record struct NpcImpact(long Presence,int Count,long Due);
    private readonly Dictionary<int,NpcImpact> npcImpacts=[];
    private readonly List<(int Id,NpcImpact? Next)> npcImpactChanges=[];
    private long npcImpactUntil;
    public long NpcImpactUntil=>npcImpactUntil;

    private bool ReceiveNpcImpact(ReadOnlySpan<byte> body)
    {
        if(body.Length!=4 || !DesktopActorTiming || TransitionPending)return false;
        var id=EoWire.Number(body[..2]);
        var count=EoWire.Number(body.Slice(2,1));
        var enabled=EoWire.Number(body.Slice(3,1))!=0;
        if(!npcPresences.TryGetValue(id,out var presence))return false;
        if(!enabled)return npcImpacts.Remove(id);
        // 63aae2 activates on the next actor tick, then 63ab2b counts
        // two more ticks before 63ab3d emits the first impact.
        npcImpacts[id]=new(presence,Math.Max(1,count),ActorTickDeadline(NowMilliseconds,3*ActorTickMilliseconds));
        return true;
    }

    internal bool TickNpcImpacts(long now)
    {
        if(npcImpacts.Count==0 || TransitionPending)return false;
        var changed=false;
        foreach(var (id,pulse) in npcImpacts)
        {
            if(npcPresences.GetValueOrDefault(id)!=pulse.Presence)
            {
                npcImpactChanges.Add((id,null));
                continue;
            }
            if(now<pulse.Due)continue;

            // The original applies the same five-pixel offset to the next paint.
            // Allow a native presentation frame to consume it before expiring.
            npcImpactUntil=now+40;
            changed=true;
            if(worldEffectSounds.Count<32)worldEffectSounds.Enqueue(new(70,1){Bank=WorldSoundBank.Client});
            var next=pulse.Count==1?(NpcImpact?)null:
                pulse with {Count=pulse.Count-1,Due=ActorTickDeadline(now,3*ActorTickMilliseconds)};
            npcImpactChanges.Add((id,next));
        }
        foreach(var (id,next) in npcImpactChanges)
        {
            if(next is {} pending)npcImpacts[id]=pending;
            else npcImpacts.Remove(id);
        }
        npcImpactChanges.Clear();
        return changed;
    }

    private void ClearNpcImpacts()
    {
        npcImpacts.Clear();
        npcImpactUntil=0;
    }
}

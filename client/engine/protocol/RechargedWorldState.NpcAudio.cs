namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly Queue<WorldSoundCue> npcStepSounds=[];
    public Func<int,int?>? NpcWalkSound {get;set;}
    public WorldSoundCue[] TakeNpcStepSoundCues()=>QueueSnapshot.Drain(npcStepSounds);
    private void NpcStepSound(WorldNpc npc)
    {
        if(npcStepSounds.Count<32 && Player is {} listener && NpcWalkSound?.Invoke(npc.DefinitionId) is >=1 and <=999 and var id)
            npcStepSounds.Enqueue(new(id,WorldSoundCue.DistanceGain(npc.X,npc.Y,listener.X,listener.Y)));
    }
    public Func<int,int?>? NpcRemovalSoundId {get;set;}
    // 517709–517a10 receives raw33/46 and removes the matching NPC.
    private bool ApplyNpcRemovalWithSound(ReadOnlySpan<byte> data)
    {
        if(data.Length!=5 || TransitionPending)return true;
        try
        {
            var id=EoWire.Number(data[..2]);
            var x=EoWire.Number(data.Slice(2,1));var y=EoWire.Number(data.Slice(3,1));
            var extra=EoWire.Number(data.Slice(4,1));
            if(x>249 || y>249)return true;
            if(npcs.TryGetValue(id,out var npc) && NpcRemovalSoundId?.Invoke(npc.DefinitionId) is >0 and var sound)
                QueueWorldEffectSound(sound,x,y,WorldSoundBank.Npc);
            QueueWorldEffectSound(extra,x,y,WorldSoundBank.Npc);
            RemoveNpc(id);
        }
        catch(InvalidDataException){} // Optional feedback cannot terminate the session.
        return true;
    }
    public Func<int,int?>? NpcAlertSoundId {get;set;}
    // 5171e5: instance short, kind char, optionally X/Y and a sound char.
    private bool ApplyNpcAlert(ReadOnlySpan<byte> data)
    {
        if(data.Length is not (3 or 6) || TransitionPending)return true;
        try
        {
            var id=EoWire.Number(data[..2]);
            var kind=EoWire.Number(data.Slice(2,1));
            int x=0,y=0,sound=0;
            if(data.Length==6)
            {
                x=EoWire.Number(data.Slice(3,1));y=EoWire.Number(data.Slice(4,1));
                sound=EoWire.Number(data.Slice(5,1));
                if(x>249 || y>249)return true;
            }
            if(npcs.TryGetValue(id,out var npc) && npc.DiedMilliseconds is null)
            {
                // The original atlas contains six complete alert pairs after the sleeping cells.
                if(kind is >=1 and <=6)npcs[id]=npc with {Alert=new(kind,NowMilliseconds)};
                if(NpcAlertSoundId?.Invoke(npc.DefinitionId) is >0 and var overrideId)sound=overrideId;
            }
            if(data.Length==6 && sound is >0 and <=999 && Player is {} listener && worldEffectSounds.Count<32)
            {
                // 517510 clamps positional volume to at least -1400 hundredths of a decibel.
                var distance=Math.Min(7,Math.Abs(x-listener.X)+Math.Abs(y-listener.Y));
                worldEffectSounds.Enqueue(new(sound,WorldSoundCue.DistanceGain(distance,0,0,0)){Bank=WorldSoundBank.Npc});
            }
        }
        catch(InvalidDataException){} // Optional feedback cannot terminate the session.
        return true;
    }
    public Func<int,int?>? NpcIdleSoundId {get;set;}
    public Func<bool>? NpcIdleSoundsEnabled {get;set;}
    internal Random NpcIdleSoundRandom {get;set;}=Random.Shared;
    private long npcIdleSoundTick=-1;
    private int npcIdleSoundCooldown;
    internal bool TickNpcIdleSounds()
    {
        if(NpcIdleSoundId is not {} soundFor || NpcIdleSoundsEnabled?.Invoke()==false ||
            TransitionPending || Player is not {} listener || worldEffectSounds.Count>=32)return false;
        var tick=NowMilliseconds/ActorTickMilliseconds;
        if(tick==npcIdleSoundTick)return false;
        npcIdleSoundTick=tick;
        var queued=false;
        // 63b70d–63b7f1 uses one map-wide cooldown, decremented for each
        // living NPC with idle sound metadata. It rolls only when ready.
        foreach(var npc in npcs.Values)
        {
            if(npc.DiedMilliseconds is not null || soundFor(npc.DefinitionId) is not (>=1 and <=999 and var sound))continue;
            if(npcIdleSoundCooldown>0){npcIdleSoundCooldown--;continue;}
            if(NpcIdleSoundRandom.Next(80)!=0)continue;
            var pitch=NpcIdleSoundRandom.Next(50);
            var shortCooldown=20+NpcIdleSoundRandom.Next(30);
            npcIdleSoundCooldown=NpcIdleSoundRandom.Next(2)==0?200:shortCooldown;
            var gain=WorldSoundCue.DistanceGain(npc.X,npc.Y,listener.X,listener.Y);
            if(gain<=0 || worldEffectSounds.Count>=32)continue;
            worldEffectSounds.Enqueue(new(sound,gain){Bank=WorldSoundBank.Npc,Frequency=pitch==0?0:22000-pitch*100});
            queued=true;
        }
        return queued;
    }
    private readonly Queue<WorldSoundCue> npcAttackSounds=[];
    public Func<int,int?>? NpcAttackSoundId {get;set;}
    private readonly record struct PendingAttackSound(int Id,long Presence,long Started);
    private readonly List<PendingAttackSound> pendingAttackSounds=[];
    public WorldSoundCue[] TakeNpcAttackSoundCues()=>QueueSnapshot.Drain(npcAttackSounds);
    private void StartNpcAttackSound(WorldNpc npc,long now)
    {
        if(!DesktopActorTiming){NpcAttackSound(npc);return;}
        if(NpcAttackSoundId is null || !npcPresences.TryGetValue(npc.Id,out var presence))return;
        // Renew the pose and its pending cue when the same actor restarts.
        for(var i=0;i<pendingAttackSounds.Count;i++)
            if(pendingAttackSounds[i].Id==npc.Id)
            {pendingAttackSounds[i]=new(npc.Id,presence,now);return;}
        if(pendingAttackSounds.Count<32)pendingAttackSounds.Add(new(npc.Id,presence,now));
    }
    internal bool TickNpcAttackSounds(long now)
    {
        var before=npcAttackSounds.Count;
        for(var i=pendingAttackSounds.Count-1;i>=0;i--)
        {
            var pending=pendingAttackSounds[i];
            if(!npcs.TryGetValue(pending.Id,out var npc) || npc.DiedMilliseconds is not null ||
                npc.AttackStartedMilliseconds!=pending.Started || npcPresences.GetValueOrDefault(pending.Id)!=pending.Presence)
            {pendingAttackSounds.RemoveAt(i);continue;}
            if(now<ActorTickDeadline(pending.Started,2*ActorTickMilliseconds))continue;
            pendingAttackSounds.RemoveAt(i);
            if(now<ActorTickDeadline(pending.Started,5*ActorTickMilliseconds))NpcAttackSound(npc);
        }
        return npcAttackSounds.Count!=before;
    }
    private void NpcAttackSound(WorldNpc npc)
    {
        if(npcAttackSounds.Count>=32 || Player is not {} listener || NpcAttackSoundId?.Invoke(npc.DefinitionId) is not {} id || id is <0 or >999)return;
        npcAttackSounds.Enqueue(new(id==0?10:id,WorldSoundCue.DistanceGain(npc.X,npc.Y,listener.X,listener.Y)){Bank=id==0?WorldSoundBank.Client:WorldSoundBank.Attack});
    }
    private sealed record NpcDeathSound(int Id,long Presence,long Started);
    private readonly List<NpcDeathSound> pendingNpcDeathSounds=[];
    private readonly Queue<WorldSoundCue> npcDeathSounds=[];
    public Func<int,int?>? NpcDeathSoundId {get;set;}
    public WorldSoundCue[] TakeNpcDeathSoundCues()
    {TickNpcDeathSounds();return QueueSnapshot.Drain(npcDeathSounds);}
    private void ScheduleNpcDeathSound(WorldNpc npc,long now)
    {
        if(pendingNpcDeathSounds.Count<32 && npcPresences.TryGetValue(npc.Id,out var presence))pendingNpcDeathSounds.Add(new(npc.Id,presence,now));
    }
    private bool TickNpcDeathSounds()
    {
        var changed=false;var now=NowMilliseconds;
        for(var index=pendingNpcDeathSounds.Count-1;index>=0;index--)
        {
            var pending=pendingNpcDeathSounds[index];
            if(!npcs.TryGetValue(pending.Id,out var npc) || npcPresences.GetValueOrDefault(pending.Id)!=pending.Presence || npc.DiedMilliseconds!=pending.Started)
            {pendingNpcDeathSounds.RemoveAt(index);continue;}
            if(now<npc.DeathSoundDeadline(pending.Started))continue;
            pendingNpcDeathSounds.RemoveAt(index);
            // Windows tests the counter before decrementing it (63b4c7).
            if(now>=npc.DeathDeadline(pending.Started) || npcDeathSounds.Count>=32 || Player is not {} listener)continue;
            var id=NpcDeathSoundId?.Invoke(npc.DefinitionId);if(id is not (>=1 and <=999))continue;
            var pitch=npc.DesktopDeathTiming?Random.Shared.Next(50):0;
            npcDeathSounds.Enqueue(new(id.Value,WorldSoundCue.DistanceGain(npc.X,npc.Y,listener.X,listener.Y))
                {Frequency=pitch==0?0:22000+pitch*100});
            changed=true;
        }
        return changed;
    }
    private void ClearNpcSounds()
    {
        npcAttackSounds.Clear();pendingAttackSounds.Clear();npcStepSounds.Clear();pendingNpcDeathSounds.Clear();npcDeathSounds.Clear();
        npcIdleSoundTick=-1;npcIdleSoundCooldown=0;ClearNpcImpacts();
    }
}

using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldNpc? LastSingleNpcAppearance {get;private set;}

    private bool ApplyNpcDeaths(byte action,ReadOnlySpan<byte> body)
    {
        if(action==45 ? body.Length!=2 : body.Length%2!=0)
            throw new InvalidDataException("Invalid NPC death notification.");

        // Decode the entire notification before mutating actor state.
        var now=NowMilliseconds;
        var changed=false;
        if(action==45)
        {
            var definition=EoWire.Number(body);
            foreach(var npc in npcs.Values.Where(npc=>npc.DefinitionId==definition).ToArray())
                changed |= MarkNpcDead(npc);
        }
        else
        {
            for(var offset=0;offset<body.Length;offset+=2)
                EoWire.Number(body.Slice(offset,2));
            for(var offset=0;offset<body.Length;offset+=2)
                if(npcs.TryGetValue(EoWire.Number(body.Slice(offset,2)),out var npc))
                    changed |= MarkNpcDead(npc);
        }
        return changed;

        bool MarkNpcDead(WorldNpc npc)
        {
            if(npc.DiedMilliseconds is not null || TransitionPending)return false;
            ScheduleNpcDeathSound(npc,now);
            npcs[npc.Id]=npc with {DiedMilliseconds=now,DesktopDeathTiming=DesktopActorTiming,UncreditedDeath=true,Speech=null,Alert=null};
            return true;
        }
    }

    private bool ApplyNpcHealthFeedback(ReadOnlySpan<byte> body)
    {
        if(body.Length%4!=0)throw new InvalidDataException("Truncated NPC health update.");
        for(var offset=0;offset<body.Length;offset+=4)
        {
            EoWire.Number(body.Slice(offset,2));
            EoWire.Number(body.Slice(offset+2,1));
            EoWire.Number(body.Slice(offset+3,1));
        }
        if(TransitionPending)return false;

        var changed=false;
        var now=NowMilliseconds;
        // The health meter activates on the next NPC tick and decrements
        // its four-tick counter on that same tick (63afe1–63b04b).
        var meterEnd=ActorTickDeadline(now,4*ActorTickMilliseconds);
        for(var offset=0;offset<body.Length;offset+=4)
        {
            var id=EoWire.Number(body.Slice(offset,2));
            if(!npcs.TryGetValue(id,out var npc) || npc.DiedMilliseconds is not null)continue;
            var health=EoWire.Number(body.Slice(offset+2,1));
            var damage=EoWire.Number(body.Slice(offset+3,1));
            npcs[id]=npc with
            {
                HealthPercent=Math.Min(100,health),HealthBarUntilMilliseconds=meterEnd,
                Hits=damage==0?npc.Hits:RecentHits(npc.Hits,damage,now)
            };
            changed=true;
        }
        return changed;
    }

    private bool? ApplyNpcsPackets(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==15 && packet[1]==220 && worldWireVersion==RechargedWireVersion.Current0459)
        {
            // 516184 → 63cc8c is a facing update without movement or an attack.
            if(packet.Length!=5 || TransitionPending)return false;
            var id=EoWire.Number(packet.Slice(2,2));
            var direction=EoWire.Number(packet.Slice(4,1));
            if(direction>3 || !npcs.TryGetValue(id,out var npc) || npc.DiedMilliseconds is not null || direction==npc.Direction)
                return false;
            npcs[id]=npc with {Direction=direction};
            return true;
        }
        if(packet[0]==241 && packet[1]==220 && worldWireVersion==RechargedWireVersion.Current0459)
            return ReceiveNpcImpact(packet[2..]);
        if(packet[0]==31 && packet[1]==220 && worldWireVersion==RechargedWireVersion.Current0459)
            return ReceiveBossFlash(packet[2..]);
        if(packet[0]==WorldNpc.HealthFeedbackAction && packet[1]==220 && worldWireVersion==RechargedWireVersion.Current0459)
            return ApplyNpcHealthFeedback(packet[2..]);
        if(packet[0] is 30 or 45 && packet[1]==220 && worldWireVersion==RechargedWireVersion.Current0459)
            return ApplyNpcDeaths(packet[0],packet[2..]);
        if(packet[0]==42 && packet[1]==220 && worldWireVersion==RechargedWireVersion.Current0459)
            return ApplyNpcRemovalWithSound(packet[2..]);
        if(packet[0]==WorldNpcAlert.DomainAction && packet[1]==220)return ApplyNpcAlert(packet[2..]);
        if(packet[0] is 7 or 50 && packet[1]==220)return ApplyNpcSpeech(packet);
        if(packet[0]==WorldNpcAttackMotion.DomainAction && packet[1]==220)
        {
            try
            {
                var pose=WorldNpcAttackMotion.Parse(packet);NpcStatusIssue=null;ObserveMissingNpc(pose.NpcId);
                if(!TransitionPending && npcs.TryGetValue(pose.NpcId,out var npc) && npc.DiedMilliseconds is null)
                {var now=NowMilliseconds;StartNpcAttackSound(npc,now);npcs[npc.Id]=npc with {Direction=pose.Direction,AttackStartedMilliseconds=now,DesktopAttackTiming=DesktopActorTiming,StatusMode=2,StatusStartedMilliseconds=npc.StatusMode==2?npc.StatusStartedMilliseconds:now};}
            }
            catch(InvalidDataException){NpcStatusIssue="An unsupported NPC motion was skipped.";}
            return true;
        }
        if(packet[0]==25 && packet[1]==220)
        {
            try
            {
                var status=WorldNpcStatus.Parse(packet);NpcStatusIssue=null;
                if(!TransitionPending && npcs.TryGetValue(status.NpcId,out var npc) && npc.DiedMilliseconds is null)
                    npcs[npc.Id]=npc with {StatusMode=status.Mode,StatusStartedMilliseconds=npc.StatusMode==status.Mode?npc.StatusStartedMilliseconds:status.Mode==0?0:NowMilliseconds};
            }
            catch(InvalidDataException){NpcStatusIssue="An unsupported NPC status was skipped.";}
            return true;
        }
        if (packet[0] is 13 or WorldNpc.SingleAppearanceAction && packet[1] == 220)
        {
            var single=packet[0]==WorldNpc.SingleAppearanceAction;
            var updates = single?WorldNpc.ParseSingleAppearance(packet):WorldNpc.ParseAppearance(packet);
            if(single)LastSingleNpcAppearance=updates.Single();
            SceneNpcAppearancePackets++;
            SceneNpcAppearanceRecords+=updates.Count;
            PurgeDeadNpcs();
            if (npcs.Count+updates.Count>1024 && npcs.Count+updates.Select(n=>n.Id).Distinct().Count(id=>!npcs.ContainsKey(id))>1024)
                throw new InvalidDataException("Too many world NPCs.");
            foreach (var npc in updates)
            {
                // Current5165d0 tests the local/protected flag (NPC+14), not mere existence.
                // Ordinary single spawns may replace/reposition an existing network instance.
                if(single && npcs.TryGetValue(npc.Id,out var present) && present.MapLocal)continue;
                ResolveMissingNpc(npc.Id);
                var retained=npcs.TryGetValue(npc.Id,out var previous) && previous.DefinitionId==npc.DefinitionId && previous.DiedMilliseconds is null;
                if(!retained)npcPresences[npc.Id]=++nextNpcPresence;
                // Authored60000+key actors can also be supplied by the server on private quest stages.
                var mapLocal=npc.Id>=60000 && CutsceneNpcInstanceId?.Invoke(npc.DefinitionId)==npc.Id;
                npcs[npc.Id]=retained?npc with {MapLocal=previous!.MapLocal || mapLocal,Speech=previous.Speech,Alert=previous.Alert,AnimationStartedMilliseconds=previous.AnimationStartedMilliseconds,StatusStartedMilliseconds=previous.StatusMode==npc.StatusMode?previous.StatusStartedMilliseconds:npc.StatusStartedMilliseconds}:npc with {MapLocal=mapLocal};
            }
            cutscene?.Ready(NowMilliseconds);
            return true;
        }
        if (packet[0] == 27 && packet[1] == 220)
        {
            // Official 0x515df0..0x515ee1: repeated short IDs, then remove each NPC.
            if ((packet.Length-2)%2 != 0) throw new InvalidDataException("Truncated NPC disappearance batch.");
            var ids = new List<int>();
            for (var offset=2; offset<packet.Length; offset+=2)
                ids.Add(EoWire.Number(packet.Slice(offset,2)));
            var changed = false;
            foreach (var id in ids)
            {
                // Keep a confirmed death briefly for rendering; ordinary disappearances vanish immediately.
                if (npcs.TryGetValue(id,out var npc) && npc.DiedMilliseconds is {} died
                    && NowMilliseconds<npc.DeathDeadline(died)) continue;
                changed |= RemoveNpc(id);
            }
            return changed;
        }
        if (packet[0] == 21 && packet[1] == 220)
        {
            // Official 0x514127: batches of ID short, X, Y, packed direction.
            if ((packet.Length-2)%5 != 0) throw new InvalidDataException("Truncated NPC movement batch.");
            var updates = new List<WorldNpc>();
            for (var offset=2; offset<packet.Length; offset+=5)
            {
                var id = EoWire.Number(packet.Slice(offset,2));
                var x = EoWire.Number(packet.Slice(offset+2,1));
                var y = EoWire.Number(packet.Slice(offset+3,1));
                var packed = EoWire.Number(packet.Slice(offset+4,1));
                var direction = packed%10;
                if (x > 249 || y > 249 || direction > 3) throw new InvalidDataException("Invalid NPC movement.");
                ObserveMissingNpc(id);
                if (npcs.TryGetValue(id,out var npc) && npc.DiedMilliseconds==null) updates.Add(npc with { X=x,Y=y,Direction=direction,AttackStartedMilliseconds=null,StatusMode=packed/10,
                    StatusStartedMilliseconds=npc.StatusMode==packed/10?npc.StatusStartedMilliseconds:packed/10==0?0:NowMilliseconds });
            }
            foreach (var npc in updates)
            {
                if(npcs.TryGetValue(npc.Id,out var previous) && (previous.X!=npc.X || previous.Y!=npc.Y))
                {
                    NpcStepSound(npc);
                    PresentNpcTerrainStep(previous,npc);
                }
                npcs[npc.Id] = npc;
            }
            return updates.Count > 0 || missingNpcs.Length>0;
        }
        return null;
    }
}

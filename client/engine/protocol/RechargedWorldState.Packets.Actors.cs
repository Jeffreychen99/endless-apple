using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Windows 5a4ea8 updates an existing visible actor in place. Positions,
    // combat and movement remain owned by their respective packets.
    private bool ApplyAppearanceChange(ReadOnlySpan<byte> data,bool playSound=true)
    {
        try{return DecodeAppearanceChange(data,playSound);}
        catch(InvalidDataException){return false;}
    }
    private bool DecodeAppearanceChange(ReadOnlySpan<byte> data,bool playSound)
    {
        if(data.Length<5 || !actors.TryGetValue(EoWire.Number(data[..2]),out var actor))return false;
        int kind=EoWire.Number(data.Slice(2,1)),value=EoWire.Number(data.Slice(4,1));
        WorldActor updated;
        switch(kind)
        {
            case 1 when data.Length>=23:
                var gear=new int[9];
                for(int i=0;i<gear.Length;i++)gear[i]=EoWire.Number(data.Slice(5+i*2,2));
                updated=actor with {Mounted=value>0,Equipment=gear};break;
            case 2 when data.Length>=6:
                updated=actor with {HairStyle=value,HairColor=EoWire.Number(data.Slice(5,1))};break;
            case 3: updated=actor with {HairColor=value};break;
            case 4: updated=actor with {Skin=Math.Min(15,value)};break;
            case 5: updated=actor with {Gender=Math.Min(1,value)};break;
            default:return false;
        }
        var playCue=playSound && DesktopActorTiming && EoWire.Number(data.Slice(3,1))>0;
        actors[actor.Id]=updated;
        if(playCue && worldEffectSounds.Count<32)worldEffectSounds.Enqueue(new(12,1){Bank=WorldSoundBank.Client});
        return true;
    }

    private bool? ApplyActorsPackets(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==241 && packet[1]==224 && worldWireVersion==RechargedWireVersion.Current0459)
            return ReceivePlayerReposition(packet[2..]);
        if(packet[1]==113 && packet[0] is PlayerHideAction or PlayerRevealAction)
            return ReceivePlayerVisibility(packet[0]==PlayerHideAction,packet[2..]);
        if (packet[0] == 13 && packet[1] == 224)
        {
            var updates = WorldActor.ParseAppearance(packet);
            if (actors.Count+updates.Count>1024 && actors.Count+updates.Count(a=>!actors.ContainsKey(a.Id))>1024)
                throw new InvalidDataException("Too many world characters.");
            foreach (var actor in updates)
            {
                if(!actors.TryGetValue(actor.Id,out var prior) || !string.Equals(prior.Name,actor.Name,StringComparison.Ordinal) || prior.Hp<=0 || prior.HealthPercent==0)
                    playerPresences[actor.Id]=++nextPlayerPresence;
                var sameCharacter=prior is not null && string.Equals(prior.Name,actor.Name,StringComparison.Ordinal);
                if(prior is not null && !sameCharacter)lifeDeathNotices.Remove(actor.Id);
                var downed=actor.Downed || worldWireVersion!=RechargedWireVersion.Current0459 && lifeDeathNotices.Contains(actor.Id);
                if(!downed && lifeDeathNotices.Remove(actor.Id) && actor.Id==playerId)Defeat=null;
                var deathStarted=downed?(sameCharacter?prior!.DeathStartedMilliseconds:null)??NowMilliseconds:(long?)null;
                var speech=prior?.Speech;
                var retained=sameCharacter && !downed && (actor.MaxHp<=0 || actor.Hp>0);
                var refreshed=actor with {Fishing=actor.Fishing is null?null:sameCharacter && prior!.Fishing is {} fishing?fishing:new(0,NowMilliseconds),GuildTag=sameCharacter?prior!.GuildTag:actor.Id==playerId?OwnGuildTag?.TrimEnd():null,GuildName=sameCharacter?prior!.GuildName:null,Downed=downed,DeathStartedMilliseconds=deathStarted,Speech=speech?.Active(NowMilliseconds)==true && retained?speech:null,
                    RecoveryStartedMilliseconds=retained?prior!.RecoveryStartedMilliseconds:null,
                    PositionRevision=sameCharacter?prior!.PositionRevision:0,
                    Faded=sameCharacter && prior!.Faded,VisibilityChanging=sameCharacter && prior!.VisibilityChanging,
                    FootprintSteps=retained?prior!.FootprintSteps:0,
                    Emote=retained && prior!.Emote?.FrameAt(NowMilliseconds) is not null?prior.Emote:null};
                actors[actor.Id] = actor.Id==playerId?refreshed with {Stamina=playerStamina,MaxStamina=playerMaxStamina}:refreshed;
                if (actor.Id == playerId)
                {
                    if(prior is not null && (prior.X!=actor.X || prior.Y!=actor.Y))
                        PruneOutOfRangeGroundItems(actor.X,actor.Y);
                    if(equipmentAcknowledged && EquipmentPending){equipmentAppearance=EquipmentAppearanceMatches(actor);ReconcileEquipment();}
                    if(predictedSteps.Count>0)ReconcilePredictedMovement(actor.X,actor.Y);
                    else MovePending = false;
                    if (PendingTransition == null) awaitingMapPlayer=awaitingRefreshActor=false;
                    ReconcileTeleportUse();ReconcileHairTool();ObserveCureAppearance();
                }
            }
            return true;
        }
        if(packet[0]==24 && packet[1]==206 && packet.Length==8)
            UnhandledMovementNotice=(24,packet[2..].ToArray().Select(b=>(int)b).ToArray());
        // Official 0x50c8e5: the own-player reply starts with X, Y and a visibility mask,
        // followed by visibility-update lists. Other-player walking has a separate opcode.
        if (packet[0] == 2 && packet[1] == 206)
        {
            if (packet.Length < 5) throw new InvalidDataException("Truncated own-player movement reply.");
            var x = EoWire.Number(packet.Slice(2,1));
            var y = EoWire.Number(packet.Slice(3,1));
            var visibility = EoWire.Number(packet.Slice(4,1));
            if (x > 249 || y > 249 || visibility > 3)
                throw new InvalidDataException("Invalid own-player movement reply.");
            var lists = packet[5..];
            var visiblePlayers = new HashSet<int>();
            var visibleNpcs = new HashSet<int>();
            if (!lists.IsEmpty || visibility != 0)
            {
                for (var list=0;list<2;list++)
                {
                    var end = lists.IndexOf((byte)255);
                    if (end < 0 || end%2 != 0 || end > 2048) throw new InvalidDataException("Invalid world visibility list.");
                    var ids = list == 0 ? visiblePlayers : visibleNpcs;
                    for (var i=0;i<end;i+=2) ids.Add(EoWire.Number(lists.Slice(i,2)));
                    lists = lists[(end+1)..];
                }
            }
            missingPlayers = visiblePlayers.Where(id => id != playerId && !actors.ContainsKey(id)).ToArray();
            missingNpcs = missingNpcs.Concat(visibleNpcs.Where(id => !npcs.ContainsKey(id))).Distinct().Take(AppearanceRecoveryCapacity).ToArray();
            if((visibility&2)!=0)
            {
                SceneNpcVisibilityUpdates++;LastVisibleNpcIds=visibleNpcs.Order().ToArray();
                NpcVisibilityCoverage=new(x,y,WorldEntityCoverage.CurrentServerNpcRadius);
                foreach(var id in npcAppearanceRequests.Keys.Where(id=>!visibleNpcs.Contains(id)).ToArray())ResolveMissingNpc(id);
            }
            foreach(var id in visibleNpcs)ObserveMissingNpc(id,expectedAppearance:true);
            // 0x50cb7a / 0x50ccc6: each mask bit makes its list authoritative.
            if ((visibility&1) != 0)
                foreach (var id in actors.Keys.Where(id => id != playerId && !visiblePlayers.Contains(id)).ToArray())
                {actors.Remove(id);lifeDeathNotices.Remove(id);playerPresences.Remove(id);}
            if ((visibility&2) != 0)
                foreach (var id in npcs.Keys.Where(id => !npcs[id].MapLocal && !visibleNpcs.Contains(id)).ToArray()) RemoveNpc(id);
            if (Player is {} own)
            {
                var predicting=predictedSteps.Count>0;
                var predictedDirection=ReconcilePredictedMovement(x,y);
                var direction = predictedDirection ?? (predicting?own.Direction:requestedDirection) ?? (x == own.X && y == own.Y+1 ? 0 :
                    x == own.X-1 && y == own.Y ? 1 : x == own.X && y == own.Y-1 ? 2 :
                    x == own.X+1 && y == own.Y ? 3 : own.Direction);
                actors[playerId] = own with { X=x,Y=y,Direction=direction,CastStartedMilliseconds=null };
            }
            PruneOutOfRangeGroundItems(x,y);
            ConfirmDashPosition();
            requestedDirection = null;
            MovePending = predictedSteps.Count>0;
            return true;
        }
        if (packet[0] is 21 or 35 && packet[1] == 206)
        {
            if (packet.Length < 7) throw new InvalidDataException("Truncated walking response.");
            var id = EoWire.Number(packet.Slice(2,2));
            var direction = EoWire.Number(packet.Slice(4,1));
            var x = EoWire.Number(packet.Slice(5,1));
            // 0x50c082..0x50c0d8 skips one padding byte when X is divisible by three.
            var yOffset = packet[0] == 21 && x % 3 == 0 ? 7 : 6;
            // The desktop handler reads this prefix and tolerates trailing extension data.
            if (packet.Length < yOffset+1) throw new InvalidDataException("Truncated walking response.");
            var y = EoWire.Number(packet.Slice(yOffset,1));
            if (x > 249 || y > 249 || direction > 3) throw new InvalidDataException("Invalid walking direction.");
            if (actors.TryGetValue(id,out var actor))
            {
                actors[id] = actor with {X=x,Y=y,Direction=direction,CastStartedMilliseconds=null};
                if(id!=playerId && (actor.X!=x || actor.Y!=y))
                {
                    if(RemoteStepSound?.Invoke(actor.X,actor.Y,x,y) is int cue)
                        QueueWorldEffectSound(cue,x,y,WorldSoundBank.Client);
                    PresentSplashStep(id,x,y);
                    PresentFootprint(id,actor.X,actor.Y,direction);
                    UpdateTerrainPress(actor.X,actor.Y,x,y);
                }
            }
            if (id == playerId)
            {
                if(predictedSteps.Count>0)ReconcilePredictedMovement(x,y);
                else MovePending=false;
            }
            return true;
        }
        return null;
    }
}

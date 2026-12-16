namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<int,int,int,int,bool>? DashCanStep {get;set;}
    private long nextDashAt,dashDeadline,walkAfterDash;
    private int dashDirection,dashDistance;
    private WorldDashPresentation? predictedDash;
    private WorldActor? dashVisualSource,dashVisualPlayer;
    /// <summary>Presentation only. Player coordinates, collision and commands remain authoritative.</summary>
    public WorldActor? PredictedDashPlayer
    {
        get
        {
            if(predictedDash is not {} dash || Player is not {Hp:>0,Sitting:false} player || castScene!=SceneRevision || TransitionPending)return null;
            if(!ReferenceEquals(player,dashVisualSource) || dashVisualPlayer?.DashPresentation!=dash)
            {dashVisualSource=player;dashVisualPlayer=player with {X=dash.ToX,Y=dash.ToY,Direction=dashDirection,DashPresentation=dash};}
            return dashVisualPlayer;
        }
    }
    private void ClearDashPrediction(bool correction)
    {
        if(correction)walkAfterDash=0;
        if(predictedDash is null)return;
        predictedDash=null;dashVisualSource=dashVisualPlayer=null;
        if(correction)MovementCorrectionRevision++;
    }
    public WorldActionOutcome DashOutcome {get;private set;}
    public WorldRecoveryRequirement RecoveryRequirement=>(InventoryUnsupported?WorldRecoveryRequirement.InventoryRefresh:WorldRecoveryRequirement.None)
        | (DashOutcome==WorldActionOutcome.Uncertain && DashPending?WorldRecoveryRequirement.PositionRefresh:WorldRecoveryRequirement.None);
    public bool DashPending=>dashDeadline>0;
    public int DashClearDistance(int id)
    {
        if(Player is not {} p || SkillDefinition(id) is not {Mode:WorldSkillUseMode.Dash} definition || DashCanStep is null)return 0;
        var origin=MovePending?MovementPosition:null;
        var direction=MovePending?PredictedMovementDirection??requestedDirection??p.Direction:p.Direction;
        var x=origin?.X??p.X;var y=origin?.Y??p.Y;var count=0;
        for(var i=0;i<definition.DashDistance;i++)
        {
            var nx=x+(direction==1?-1:direction==3?1:0);var ny=y+(direction==2?-1:direction==0?1:0);
            if(nx is <0 or >249 || ny is <0 or >249 || IsOccupied(nx,ny) || !DashCanStep(x,y,nx,ny))break;
            count++;x=nx;y=ny;
        }
        return count;
    }
    private void ConfirmDashPosition()
    {
        if(!DashPending)return;
        // Retain the dispatch clock on matching confirmation; never replay the glide.
        var matching=Player is {} player && castScene==SceneRevision
            && player.X==castX+(dashDirection==1?-dashDistance:dashDirection==3?dashDistance:0)
            && player.Y==castY+(dashDirection==2?-dashDistance:dashDirection==0?dashDistance:0);
        if(matching && Player is {} confirmed)
        {
            actors[playerId]=confirmed with {DashPresentation=predictedDash??new(castX,castY,confirmed.X,confirmed.Y,NowMilliseconds)};
            // The Dash replaces the old walking cadence. Its successor starts at
            // the glide endpoint, or immediately if confirmation arrives later.
            lastWalkSent=Math.Min(lastWalkSent,walkAfterDash-LocalStepMilliseconds);
        }
        ClearDashPrediction(!matching);
        FinishSkillDiagnostic(dashDiagnostic,"position-confirmed");
        DashOutcome=WorldActionOutcome.Confirmed;dashDeadline=0;PendingSkillUse=null;castSent=false;castRoster=null;castDefinition=null;
        SkillUseStatus="Dash position confirmed.";
    }
    private bool ExpireDash(long now)
    {
        if(dashDeadline<=0 || now<dashDeadline || DashOutcome==WorldActionOutcome.Uncertain)return false;
        FinishSkillDiagnostic(dashDiagnostic,"timeout");
        ClearDashPrediction(true);
        DashOutcome=WorldActionOutcome.Uncertain;SkillUseStatus="Dash unconfirmed. Reconnect before moving.";return true;
    }
    public Func<int,WorldSkillUse?>? SkillUseDefinition {get;set;}
    public int? PendingSkillUse {get;private set;}
    public string? SkillUseStatus {get;private set;}
    private WorldSkills? castRoster;
    private bool castSent;
    private int castScene,castPartyGeneration,castX,castY,castHp;
    private WorldSkillUse? castDefinition;
    private WorldPlayerSkillTarget? castTarget;
    private WorldTileSkillTarget? castTile;
    private WorldNpcSkillTarget? castNpc;
    public Func<int,bool>? CanTargetSkillNpc {get;set;}
    public Func<int,bool?>? NpcDiscoveredWeakness {get;set;}
    public Func<int,int,bool>? CanTargetSkillTile {get;set;}
    private bool SkillTileCurrent(WorldTileSkillTarget tile)=>tile.SceneRevision==SceneRevision && tile.X is >=0 and <=249 && tile.Y is >=0 and <=249 && CanTargetSkillTile?.Invoke(tile.X,tile.Y)==true;
    public WorldTileSkillTarget? ChooseSkillTile(int id,int x,int y)=>CanUseSkill(id) && SkillDefinition(id)?.Mode==WorldSkillUseMode.Coordinate && SkillTileCurrent(new(x,y,SceneRevision))?new(x,y,SceneRevision):null;
    public bool CanUseTileSkill(int id,WorldTileSkillTarget tile)=>CanUseSkill(id) && SkillDefinition(id)?.Mode==WorldSkillUseMode.Coordinate && SkillTileCurrent(tile);
    private long castDue;
    public bool CanUsePartySkills=>PartyReady;
    private void InvalidatePartySkill()
    {if(!castSent && castDefinition?.Mode==WorldSkillUseMode.Party && (!PartyReady || castPartyGeneration!=partyGeneration))CancelUnsentSkillUse();}
    public int? PreparingSkill=>castDue>0 && !castSent?PendingSkillUse:null;
    private WorldSkillUse? SkillDefinition(int id)
    {var definition=SkillUseDefinition?.Invoke(id);return definition is {Valid:true}?definition:null;}
    private bool PlayerSkillMapAllowed(WorldSkillUse definition)=>!definition.RequiresPlayerCombatMap || IsPlayerCombatMap?.Invoke()==true;
    private bool SkillGroupEligible(WorldSkillUse definition)=>(definition.Mode!=WorldSkillUseMode.Party || PartyReady) && (definition.Mode!=WorldSkillUseMode.Coordinate || CanTargetSkillTile is not null) && (definition.Mode!=WorldSkillUseMode.ActorDamage || npcs.Values.Any(SkillNpcEligible)
            || PlayerSkillMapAllowed(definition) && actors.Values.Any(a=>a.Hp>0 && a.HealthPercent!=0 && playerPresences.ContainsKey(a.Id)))
        && (definition.Mode!=WorldSkillUseMode.Fishing || CanStartFishing)
        && (definition.Mode is not (WorldSkillUseMode.Npc or WorldSkillUseMode.NpcInspect) || npcs.Values.Any(n=>SkillNpcEligible(n) && (definition.Mode!=WorldSkillUseMode.NpcInspect || NpcDiscoveredWeakness?.Invoke(n.DefinitionId) is not null)));
    private bool CastDefinitionUnchanged(int id)=>SkillDefinition(id)==castDefinition && castDefinition is {} definition
        && (definition.Mode!=WorldSkillUseMode.Party || castPartyGeneration==partyGeneration);
    public string? SkillResourceRestriction(int id)
    {
        if(SkillDefinition(id) is not {} definition || Player is not {} player)return null;
        if(definition.TpCost>0 && (player.Tp is null || player.Tp<definition.TpCost))return player.Tp is null?"TP unavailable":$"Requires {definition.TpCost} TP";
        if(definition.StaminaCost>0 && (player.Stamina is null || player.Stamina<definition.StaminaCost))return player.Stamina is null?"Stamina unavailable":$"Requires {definition.StaminaCost} stamina";
        return null;
    }
    private bool HasFacingTrap(WorldActor caster)
    {
        int x=caster.X+(caster.Direction==1?-1:caster.Direction==3?1:0);
        int y=caster.Y+(caster.Direction==0?1:caster.Direction==2?-1:0);
        foreach(var device in GroundDevices)
            if(device.Kind==GroundDeviceKind.Trap && device.X==x && device.Y==y && (device.Expires==0 || device.Expires>NowMilliseconds))return true;
        return false;
    }
    private bool SkillUseEligible(int id,bool allowMoving=false)=>SkillResourceRestriction(id) is null && !HumanVerificationRequired && Entered && !TransitionPending && !CutsceneInputLocked && (!MovePending || allowMoving && SkillDefinition(id)?.Mode==WorldSkillUseMode.Dash)
        && !InventoryTransferBusy && !EquipmentPending && !ItemUsePending && !PosturePending && !StatSpendPending && !Harvest.Pending
        && PendingPickup is null && !ShopPending && !shopTradeInFlight && !shopOpenInFlight && shopNpc is null && (dialogueNpc is null || InitialDialoguePending)
        && !talkQueued && transportNpc is null && !travelQueued && Player is {Hp:>0,Downed:false} caster
        && SkillDefinition(id) is {} definition && (definition.RequiresFrontTrap?caster.Sitting && HasFacingTrap(caster):!caster.Sitting) && (definition.Mode!=WorldSkillUseMode.Dash || !DashPending && NowMilliseconds>=nextDashAt && DashClearDistance(id)>0) && (definition.Mode!=WorldSkillUseMode.Instrument || EquippedInstrument?.Invoke(caster) is not null) && SkillGroupEligible(definition) && Skills?.Entries.FirstOrDefault(s=>s.Id==id) is {} skill
        && Skills.Remaining(skill,NowMilliseconds)==0;
    public bool CanUseSkill(int id)=>bufferedDash is null && PendingSkillUse is null && !SkillsPending && SkillUseEligible(id,allowMoving:true);
    public Func<bool>? IsPlayerCombatMap {get;set;}
    private bool PlayerSkillAllowed(int id)=>SkillDefinition(id) is {Mode:WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage} definition
        && PlayerSkillMapAllowed(definition);
    public IReadOnlyList<WorldPlayerSkillTarget> PlayerSkillTargets(int id)=>CanUseSkill(id) && PlayerSkillAllowed(id)
        ?actors.Values.Where(a=>a.Id>0 && a.Hp>0 && a.HealthPercent!=0 && playerPresences.ContainsKey(a.Id)).OrderBy(a=>a.Id==playerId?0:1).ThenBy(a=>a.Name,StringComparer.OrdinalIgnoreCase)
            .Select(a=>new WorldPlayerSkillTarget(a.Id,a.Name,SceneRevision,playerPresences[a.Id])).ToArray():[];
    private bool SkillTargetCurrent(WorldPlayerSkillTarget target)=>PlayerPresenceCurrent(target.PlayerId,target.Name,target.SceneRevision,target.Presence)
        && actors[target.PlayerId] is {Hp:>0,HealthPercent:not 0};
    public bool CanUsePlayerSkill(int id,WorldPlayerSkillTarget target)=>CanUseSkill(id) && PlayerSkillAllowed(id) && SkillTargetCurrent(target);
    private bool SkillNpcEligible(WorldNpc npc)=>WorldNpc.IsAddressableInstance(npc.Id,worldWireVersion) && npc.DiedMilliseconds is null && npc.HealthPercent!=0 && npcPresences.ContainsKey(npc.Id) && CanTargetSkillNpc?.Invoke(npc.DefinitionId)==true;
    public IReadOnlyList<WorldNpcSkillTarget> NpcSkillTargets(int id)=>CanUseSkill(id) && SkillDefinition(id)?.Mode is WorldSkillUseMode.Npc or WorldSkillUseMode.NpcInspect or WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage
        ?npcs.Values.Where(n=>SkillNpcEligible(n) && (SkillDefinition(id)?.Mode!=WorldSkillUseMode.NpcInspect || NpcDiscoveredWeakness?.Invoke(n.DefinitionId) is not null))
            .OrderBy(n=>Math.Abs(n.X-Player!.X)+Math.Abs(n.Y-Player.Y)).ThenBy(n=>n.Id)
            .Select(n=>new WorldNpcSkillTarget(n.Id,n.DefinitionId,QuestNpcName?.Invoke(n.DefinitionId)??"Creature",n.X,n.Y,SceneRevision,npcPresences[n.Id])).ToArray():[];
    private bool SkillNpcCurrent(WorldNpcSkillTarget target)=>target.SceneRevision==SceneRevision && target.Presence>0 && WorldNpc.IsAddressableInstance(target.NpcId,worldWireVersion)
        && npcPresences.GetValueOrDefault(target.NpcId)==target.Presence && npcs.TryGetValue(target.NpcId,out var npc)
        && npc.DefinitionId==target.DefinitionId && string.Equals(target.Name,QuestNpcName?.Invoke(npc.DefinitionId)??"Creature",StringComparison.Ordinal) && npc.DiedMilliseconds is null && npc.HealthPercent!=0 && CanTargetSkillNpc?.Invoke(npc.DefinitionId)==true;
    public bool CanUseNpcSkill(int id,WorldNpcSkillTarget target)=>CanUseSkill(id) && SkillDefinition(id)?.Mode is WorldSkillUseMode.Npc or WorldSkillUseMode.NpcInspect or WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage && SkillNpcCurrent(target)
        && (SkillDefinition(id)?.Mode!=WorldSkillUseMode.NpcInspect || NpcDiscoveredWeakness?.Invoke(target.DefinitionId) is not null);
    public WorldNpcSkillInspection? InspectNpcSkill(int id,WorldNpcSkillTarget target)=>CanUseNpcSkill(id,target) && SkillDefinition(id)?.Mode==WorldSkillUseMode.NpcInspect
        && NpcDiscoveredWeakness?.Invoke(target.DefinitionId) is bool weakness?new(target.Name,weakness):null;
    public bool RequestSkill(int id,WorldPlayerSkillTarget? target=null,WorldTileSkillTarget? tile=null,WorldNpcSkillTarget? npc=null)
    {
        if(!CanUseSkill(id) || SkillDefinition(id)?.Mode==WorldSkillUseMode.NpcInspect)return false;
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Fishing)
            return target is null && tile is null && npc is null && BeginFishing(id);
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Instrument)
            return target is null && tile is null && npc is null && OpenInstrument(id);
        if(SkillDefinition(id)?.Mode is WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage
            ?(target is null)==(npc is null) || target is not null && (!PlayerSkillAllowed(id) || !SkillTargetCurrent(target)) || npc is not null && !SkillNpcCurrent(npc)
            :target is not null)return false;
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Coordinate?tile is null || !SkillTileCurrent(tile):tile is not null)return false;
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Npc?npc is null || !SkillNpcCurrent(npc):SkillDefinition(id)?.Mode is not (WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage) && npc is not null)return false;
        if((MovePending || LocalWalkPresentationPending)
            && SkillDefinition(id)?.Mode==WorldSkillUseMode.Dash)
            return BufferDash(id);
        if(InitialDialoguePending)DismissDialogue();
        var clear=DashClearDistance(id);
        CancelMovementIntent();
        dashDirection=Player!.Direction;dashDistance=clear;
        if(!moves.Writer.TryWrite(new(CommandKind.SkillUse,id,Generation:SceneRevision)))return false;
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Dash){DashOutcome=WorldActionOutcome.Queued;dashDiagnostic=new("dash",CurrentMapId,SceneRevision,id,NowMilliseconds);}
        PendingSkillUse=id;castRoster=Skills;castSent=false;castDue=0;castScene=SceneRevision;castDefinition=SkillDefinition(id)!;castPartyGeneration=partyGeneration;
        castTarget=target;castTile=tile;castNpc=npc;castX=Player!.X;castY=Player.Y;castHp=Player.Hp;SkillUseStatus="Sending skill…";return true;
    }
    private bool CastActorTargetCurrent()=>castDefinition?.Mode switch
    {
        WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage=>castNpc is {} npc?SkillNpcCurrent(npc):castTarget is {} player && PendingSkillUse is {} id && PlayerSkillAllowed(id) && SkillTargetCurrent(player),
        WorldSkillUseMode.Npc=>castNpc is {} npc && SkillNpcCurrent(npc),
        _=>true
    };
    private byte[]? DispatchSkillUse(WorldCommand input,RechargedSession session)
    {
        if(input.Generation!=SceneRevision || PendingSkillUse!=input.Value || castSent || castDue>0)return null;
        if(!ReferenceEquals(castRoster,Skills) || SkillsPending || !SkillUseEligible(input.Value) || !CastDefinitionUnchanged(input.Value)
            || !CastActorTargetCurrent())
        {InterruptSkillUse();SkillUseStatus="Skill selection changed. Choose it again.";return null;}
        if(castDefinition?.Mode==WorldSkillUseMode.Coordinate && (castTile is null || !SkillTileCurrent(castTile)))
        {InterruptSkillUse();SkillUseStatus="Spell target changed. Choose it again.";return null;}
        if(castDefinition!.PreparationMilliseconds>0)
        {castDue=NowMilliseconds+castDefinition.PreparationMilliseconds;UpdatePreparationStatus(NowMilliseconds);return null;}
        return SendSkill(input.Value,session);
    }
    private byte[]? SendSkill(int id,RechargedSession session)
    {
        if(castDefinition!.Mode==WorldSkillUseMode.Dash)
        {
            if(Player!.X!=castX || Player.Y!=castY || Player.Direction!=dashDirection || DashClearDistance(id)!=dashDistance)
            {InterruptSkillUse();return null;}
            DashOutcome=WorldActionOutcome.Sent;castSent=true;dashDeadline=NowMilliseconds+7000;nextDashAt=NowMilliseconds+castDefinition.CooldownMilliseconds;
            predictedDash=new(castX,castY,castX+(dashDirection==1?-dashDistance:dashDirection==3?dashDistance:0),
                castY+(dashDirection==2?-dashDistance:dashDirection==0?dashDistance:0),NowMilliseconds);
            walkAfterDash=NowMilliseconds+WorldDashPresentation.DurationMilliseconds;
            SkillUseStatus="Dashing…";
            return session.Dash(id,dashDirection,castX,castY,dashDistance);
        }
        castDue=0;var request=castNpc is {} npc?session.UseNpcSkill(id,npc.NpcId):castDefinition!.Mode is WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage?session.UsePlayerSkill(id,castTarget!.PlayerId):castDefinition.Mode==WorldSkillUseMode.Coordinate?session.UseTileSkill(id,castTile!.X,castTile.Y):session.UseSkill(id,castDefinition.Mode);
        // Current6be592..6be5ac starts the local pose at dispatch, after
        // preparation. A pose records an attempted action, never a server outcome.
        if(Player is {} caster)actors[playerId]=caster with {CastStartedMilliseconds=NowMilliseconds,AttackStartedMilliseconds=null};
        BeginSkillRefreshDiagnostic();
        castSent=true;SkillsPending=true;skillsDeadline=NowMilliseconds+10000;
        SkillUseStatus="Skill sent to server. Refreshing cooldowns…";
        return request;
    }
    private void UpdatePreparationStatus(long now)
    {SkillUseStatus=$"Preparing skill… {Math.Max(1,(castDue-now+999)/1000)}s";}
    private byte[]? AdvanceSkillUse(RechargedSession session,long now)
    {
        if(PreparingSkill is not {} id)return null;
        // Mobile cancellation is conservative: a changed selection, player state
        // or another action cannot leave an unattended delayed cast behind.
        if(castScene!=SceneRevision || !ReferenceEquals(castRoster,Skills) || SkillsPending || !SkillUseEligible(id)
            || !CastDefinitionUnchanged(id) || Player!.X!=castX || Player.Y!=castY || Player.Hp<castHp
            || castDefinition?.Mode==WorldSkillUseMode.Coordinate && (castTile is null || !SkillTileCurrent(castTile))
            || !CastActorTargetCurrent())
        {CancelUnsentSkillUse();return null;}
        if(now<castDue){UpdatePreparationStatus(now);return null;}
        return SendSkill(id,session);
    }
    private void SkillRosterConfirmed()
    {
        // A fresh roster establishes availability/cooldowns only. It does not
        // prove healing, costs, movement, damage or another cast outcome.
        if(PendingSkillUse is null || !castSent)return;
        PendingSkillUse=null;castSent=false;castRoster=null;castDefinition=null;castTarget=null;castTile=null;castNpc=null;castDue=0;SkillUseStatus="Skill sent to server.";
    }
    public void CancelUnsentSkillUse(){if(bufferedDash is not null)CancelBufferedDash("Dash canceled.");if(!castSent)InterruptSkillUse();}
    private void InterruptSkillUse()
    {ClearDashPrediction(true);FinishSkillDiagnostic(dashDiagnostic,castSent?"interrupted":"canceled");if(castDefinition?.Mode==WorldSkillUseMode.Dash && PendingSkillUse is not null)DashOutcome=castSent?WorldActionOutcome.Uncertain:WorldActionOutcome.Canceled;dashDeadline=0;if(PendingSkillUse is not null)SkillUseStatus=castSent?"Skill response unconfirmed. Refresh Skills.":"Skill use canceled.";PendingSkillUse=null;castRoster=null;castDefinition=null;castTarget=null;castTile=null;castNpc=null;castSent=false;castDue=0;}
    private bool ApplySkillUseRefusal(ReadOnlySpan<byte> packet)
    {
        // Current525aa6..52617b: reason char + skill short. Only6/7 are
        // established cast refusals (EDS303/304);0..2 concern slot assignment.
        if(packet.Length!=5){SkillUseStatus="An unsupported skill response was skipped.";return true;}
        try
        {
            var reason=EoWire.Number(packet.Slice(2,1));var id=EoWire.Number(packet.Slice(3,2));
            if(reason is not (6 or 7) || id<=0)return true;
            if(PendingSkillUse!=id || !castSent || TransitionPending)return true;
            if(castDefinition?.Mode==WorldSkillUseMode.Dash){FinishSkillDiagnostic(dashDiagnostic,"refused");DashOutcome=WorldActionOutcome.Rejected;}
            ClearDashPrediction(true);dashDeadline=0;
            PendingSkillUse=null;castRoster=null;castDefinition=null;castTarget=null;castTile=null;castNpc=null;castSent=false;castDue=0;
            SkillUseStatus=reason==6?"You are exhausted (no more tp)":"You are exhausted (no more sp)";
        }
        catch(InvalidDataException){SkillUseStatus="An unsupported skill response was skipped.";}
        return true;
    }
}

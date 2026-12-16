using System.Text.Json;
using System.Threading.Channels;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public sealed record PlaytestCommand(long Id,string Op,int? X=null,int? Y=null,int? Target=null,
    int? Index=null,int? Direction=null,string? Section=null,int? MapId=null,string? Key=null,bool Reconcile=false,int[]? ExcludeTargets=null,int? OpportunityDefinition=null,int[]? OpportunityDefinitions=null,int? MinFightHp=null,int? CombatReserveHp=null,int? PreferredTarget=null,int[]? PrimaryDefinitions=null,bool HuntContinuation=false,bool ApproachOnly=false,string? Attribute=null,int? AttackRange=null,int? GatherReserveHp=null,bool Kite=false,bool MiningLure=false,int[]? ResourceTypes=null,int? MiningResumeHp=null,string? RecoveryIntent=null,int[][]? LureAvoidTiles=null,Dictionary<int,string>? MiningPursuitBits=null,bool GroundCollection=false,int? ThreatRadius=null,bool UseDash=true,bool HandCollection=false,int? ToolAttackIntervalMs=null,bool IsolatedFight=false,bool NearestRangedTarget=false,bool DirectStep=false,bool HoldPosition=false,bool TravelOnly=false,bool DefensivePosition=false,int? AttackBatchSize=null,int? HealAtMissingHp=null,int[]? EmergencyMeleeDefinitions=null,int[]? RecoveryMeleeLoadout=null);

/// <summary>Single-action, bounded headless controller. Tick only on the shared session loop.</summary>
public sealed partial class PlaytestController(ItemCatalog items,NpcCatalog npcs,Action<string> output,Action stop,bool manualControl=false)
{
    private readonly PlaytestActivityOwner activity=new();
    private int emergencyMeleeMap,emergencyMeleeWeapon,emergencyMeleeShield,emergencyMeleeReserve;
    private HashSet<int> emergencyMeleeDefinitions=[];

    private readonly Channel<PlaytestCommand> commands=Channel.CreateBounded<PlaytestCommand>(8);
    private readonly Dictionary<string,string> previous=new();
    private long lastId,deadline,nextStep,started,idleNotBefore,handoffDamage,huntHandoffUntil;
    private int readyScene=-1;
    private int startMap,lastHp,lastMaxHp,steps;
    private readonly PlaytestPostureRecovery postureRecovery=new();
    private readonly PlaytestSeatWait seatWait=new();
    private (int Map,int Scene,int X,int Y,int Reserve,long Until)? heldFightHandoff;
    private int? miningResumeHp;
    private int[] miningResourceTypes=[3];
    private readonly PlaytestMiningRestMemory miningRestMemory=new();
    private WorldQuestJournal? startJournal;
    private WorldQuestTaskNotice? startQuestTask;
    private WorldQuestUpdate? startQuestUpdate;
    private WorldQuestHistory? startQuestHistory;
    private WorldQuestDialog? startDialogue;
    private bool miningTelemetry;
    private long miningTelemetryAt,miningDamageSequence;
    private WorldExperience? startExperience;
    private bool sent;
    private int stopRequested;
    private readonly System.Collections.Concurrent.ConcurrentQueue<PlaytestCommand> observations=new();
    private int? observedHp;
    private CombatHit? previousPlayerHit;
    private int observedMaxHp;
    private int largestHit, lastHit;
    private readonly Dictionary<(int Map,int Definition,int Attacker),long> competitionHits=new();
    private static int HealthFloor(PlaytestCommand c,WorldActor p)=>c.CombatReserveHp ?? (int)Math.Ceiling(p.MaxHp*.4);

    private readonly SpikeRoomRecovery spikeRoomRecovery=new();
    private long lastDamage;
    private readonly PlaytestDamageArea damageArea=new();
    private readonly PlaytestRetreat emergencyRoute=new();
    private const int IdleDangerRadius=4;
    private readonly MiningGuardianEvidence guardianEvidence=new();
    private volatile bool stopWhenSafe;
    public void RequestSafeStop()=>stopWhenSafe=true;
    private long gatherAttackBaseline;
    private int refreshBaseline;
    private readonly PlaytestItemCooldowns itemCooldowns=new();
    private ItemAppearance? restorativeDefinition;
    private int startRefreshRequests;
    private WorldHarvestReward? startHarvest;
    private WorldItemPickup? startPickup;
    private WorldItemDrop? startDrop;
    private bool pickupRequestObserved;
    private bool deathAnnounced;
    private int startLockerWireRevision,startObjectRequestRevision,startChestOpenRevision;
    public bool Enqueue(PlaytestCommand command)
    {
        if(command.Op is "range" or "#range")command=command with {Op="observe",Section="range"};
        if(command.Op is "market-read" or "market-write")return marketReads.Writer.TryWrite(command);
        if(command.Op=="safe-stop"){RequestSafeStop();return true;}
        if(command.Op=="stop"){Interlocked.Exchange(ref stopRequested,1);return true;}
        if(command.Op=="observe" && (activity.Command is not null || activity.Recovery.Active)){if(observations.Count>=8)return false;observations.Enqueue(command);return true;}
        return commands.Writer.TryWrite(command);
    }
    private static string Key(object value)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))))[..16];
    private static string ItemKey(ItemDescriptor item)=>Key(item.ToArray());
    private string Name(int id)=>items.Find(id)?.Name??$"Item {id}";

    public void Tick(RechargedWorldState world,WorldMap map)
    {
        world.CanFillWater=(x,y)=>map.TileTypes.GetValueOrDefault((x,y))==64;
        world.CanBank=npcs.CanBank;
        if(Interlocked.Exchange(ref stopRequested,0)!=0){world.CancelMovementIntent();world.Harvest.Cancel();stop();return;}
        if(observations.TryDequeue(out var observation))Observe(observation,world,map);
        ObserveEmergencyCombat(world,map,Environment.TickCount64);
        // Read the opt-in policy before idle danger can cancel an unstarted
        // approach. This configures recovery only; it never dispatches the walk.
        if(world.Entered && commands.Reader.TryPeek(out var configured))ConfigureEmergencyMelee(world,configured);

        if(world.Player is {} observed)
        {
            spikeRoomRecovery.Observe(world.CurrentMapId,world.SceneRevision,observed.X,observed.Y,observed.Hp,observed.MaxHp,
                world.Entered && !world.TransitionPending && !world.MovePending && !world.DashPending
                    && !world.MovementRecoveryPending && !world.ItemUsePending,Environment.TickCount64,
                activity.Recovery.Active && activity.Recovery.NoRouteCount>0 && !Threatened(world));
            guardianEvidence.Observe(world.SceneRevision,observed,world.Npcs,id=>npcs.Type(id)==2);
            if(!world.MovePending)postureRecovery.Observe(world.CurrentMapId,observed.X,observed.Y);
            if(observedHp is {} prior && ObservedHealthLoss.Between(prior,observedMaxHp,observed.Hp,observed.MaxHp) is >0 and var loss)
            {
                largestHit=Math.Max(largestHit,loss);lastHit=loss;
                if(activity.Command?.Op=="fight"){activity.Combat.Damage+=loss;activity.Combat.LargestHit=Math.Max(activity.Combat.LargestHit,loss);}
                lastDamage=Environment.TickCount64;
                if(emergencyMeleeMap==world.CurrentMapId && emergencyMeleeDefinitions.Count>0)
                    damageArea.ObserveLoss(world.CurrentMapId,world.SceneRevision,observed.X,observed.Y,lastDamage,
                        observed.Hits,loss,previousPlayerHit,world.NpcHitBeforeVitals);
                else damageArea.Observe(world.CurrentMapId,world.SceneRevision,observed.X,observed.Y,lastDamage);
                if(miningTelemetry || activity.Mining.Sequence || activity.Command?.MiningLure==true)
                {
                    var attackers=PlaytestMiningDamage.Candidates(world.Npcs,observed.Id,lastDamage);
                    output(JsonSerializer.Serialize(new {status="mining-damage",sequence=++miningDamageSequence,
                        map=world.CurrentMapId,scene=world.SceneRevision,observedMs=lastDamage,amount=loss,
                        hpBefore=prior,hp=observed.Hp,maxHp=observed.MaxHp,x=observed.X,y=observed.Y,
                        phase=PlaytestMiningDamage.Phase(activity.Recovery.Active,activity.Mining.Sequence,activity.Command?.MiningLure==true,activity.Command?.Op),
                        attribution=attackers.Length==0?"unknown":"candidate",
                        candidateAttackers=attackers.Select(n=>new {n.Id,n.DefinitionId,ageMs=lastDamage-n.AttackObservedMilliseconds})}));
                }
            }
            previousPlayerHit=observed.Hits.Count==0?null:observed.Hits[^1];
            observedHp=observed.Hp;
            observedMaxHp=observed.MaxHp;
            if(observed.Hp<=0 && !deathAnnounced)
            {
                deathAnnounced=true;
                world.CancelMovementIntent();world.Harvest.Cancel();
                RetreatDiagnostic(world,"player-dead",activity.Command?.Op??"idle");
            }
            else if(observed.Hp>0)deathAnnounced=false;

        }
        var now=Environment.TickCount64;
        if(marketRead is not null)nextSaleBadgeRefresh=now+15000;
        TickMarketRead(world);
        if(!stopWhenSafe && !activity.Recovery.Active)TickSaleBadge(world,now);
        if(miningTelemetry && now>=miningTelemetryAt && world.Entered && !world.TransitionPending && world.Player is {} tracked)
        {
            miningTelemetryAt=now+500;
            output(JsonSerializer.Serialize(new {status="mining-observation",map=world.CurrentMapId,scene=world.SceneRevision,observedMs=now,
                width=map.Width,height=map.Height,settled=!world.MovePending,damageAgeMs=now-lastDamage,
                player=new {tracked.Id,tracked.X,tracked.Y,tracked.Hp,tracked.MaxHp},experience=world.Experience,
                guardians=world.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).Take(64)
                    .Select(n=>new {n.Id,n.DefinitionId,n.X,n.Y,targetId=n.AttackTargetId,targetKind=n.AttackTargetKind,
                        attackAgeMs=n.AttackObservedMilliseconds is {} hit?(long?)(now-hit):null})}));
        }
        RememberHuntSightings(world,now);
        foreach(var npc in world.Npcs)
            foreach(var hit in npc.Hits)
                if(hit.AttackerId is {} attacker && attacker!=world.Player?.Id && now-hit.StartedMilliseconds<=60000)
                    competitionHits[(world.CurrentMapId,npc.DefinitionId,attacker)]=Math.Max(competitionHits.GetValueOrDefault((world.CurrentMapId,npc.DefinitionId,attacker)),hit.StartedMilliseconds);
        foreach(var key in competitionHits.Where(k=>k.Key.Map!=world.CurrentMapId || now-k.Value>60000).Select(k=>k.Key).ToArray())competitionHits.Remove(key);
        if(world.Entered && !world.TransitionPending && readyScene!=world.SceneRevision)
        {
            readyScene=world.SceneRevision;activity.Recovery.RestTarget=null;
            activity.Loot.End();
            idleNotBefore=now+750; // Allow the route driver to consume ready and send its next bounded action.
        }
        if(world.Entered && !world.TransitionPending && world.Player is {} ready)
            emergencyRoute.Observe(world.CurrentMapId,ready.X,ready.Y,!activity.Recovery.Active && now-lastDamage>10000 && !Threatened(world));
        if(stopWhenSafe && world.Entered && !world.TransitionPending && world.Player is {Hp:>0})
        {
            if(SeparatedFromHuntThreats(world,map,now) && now-lastDamage>3000 && !world.MovePending)
            {output(JsonSerializer.Serialize(new {status="safe-stop-confirmed",mapId=world.CurrentMapId,hp=world.Player.Hp}));stop();return;}
            if(!activity.Recovery.Active)BeginEscape(world,"Safe stop requested; returning to safety before disconnecting.");
        }
        if(activity.Recovery.Active)
        {
            if(TryRecoveryCommand(world,map,now))return;
            var queuedTravel=commands.Reader.TryPeek(out var queued) && queued.Op=="walk"
                && queued.MapId==world.CurrentMapId && queued.Target is null && (queued.MinFightHp is null || queued.TravelOnly)
                && !queued.MiningLure && !queued.GroundCollection && !queued.HandCollection;
            var settled=world.Entered && !world.TransitionPending && !world.MovePending && !world.MovementRecoveryPending
                && !world.DashPending && !world.PosturePending && !world.EquipmentPending && !world.ItemUsePending
                && world.PendingPickup is null && !world.CutsceneInputLocked && !world.InventoryUnsupported
                && world.RecoveryRequirement==WorldRecoveryRequirement.None && world.Player is {Sitting:false};
            if(world.Player is {} traveller && PlaytestMovementRecovery.CanResumeTravel(queuedTravel,
                activity.Recovery.RequireRest,stopWhenSafe,settled,traveller.Hp,traveller.MaxHp,now-lastDamage<=3000?lastHit:0,now-lastDamage,directContinuation:queued?.DirectStep==true))
            {
                activity.Recovery.End();
                idleNotBefore=Math.Max(idleNotBefore,now+750);
                output(JsonSerializer.Serialize(new {status="travel-recovery-handoff",actionId=queued!.Id,mapId=world.CurrentMapId,hp=traveller.Hp}));
            }
            else {Escape(world,map,now);return;}
        }
        // A pending receipt can take seconds. Let the controller respond to an approaching enemy.
        if(marketRead is {Op:"market-write",Section:not ("auction-sell" or "auction-collect" or "auction-collect-all")} && activity.Command?.Op!="fight"
            && !Threatened(world) && now-lastDamage>=3000)return;
        // Actor packets can arrive before world entry. Only a ready scene may
        // start idle recovery or cancel the first actual hunt command.
        if(!manualControl && world.Entered && !world.TransitionPending && activity.Command is null
            && !commands.Reader.TryPeek(out _) && world.Player is {} idle && idle.Hp>0
            && !seatWait.Pending(world.CurrentMapId,world.SceneRevision,idle.X,idle.Y,idle.Sitting,idle.ChairSitting,idle.Hp,now)
            && !(heldFightHandoff is {} held && held.Map==world.CurrentMapId && held.Scene==world.SceneRevision
                && (held.X,held.Y)==(idle.X,idle.Y) && !idle.Sitting && idle.Hp>held.Reserve && now<held.Until)
            && !CanHandOffLoot(idle,activity.Loot.Reserve,0,now)
            && PlaytestMovementRecovery.ShouldEscapeIdle(now-lastDamage<3000 && (now>=huntHandoffUntil || lastDamage>handoffDamage),
                now>=idleNotBefore,InMeleeRange(world,map) && !(miningTelemetry && RestSiteSafe(world,map,now)),
                world.QuestDialogue is not null || world.DialogueStatus is not null))
        {BeginEscape(world,"Idle near incoming danger.");Escape(world,map,now);return;}
        // Leave queued destination-map input untouched until the shared engine
        // has finished loading. This lets an explicitly queued route leave a
        // portal immediately without bypassing authoritative scene readiness.
        if(activity.Command is null && world.TransitionPending)return;
        if(activity.Command is null)
        {
            if(!commands.Reader.TryRead(out var command))return;
            if(command.Id<=lastId || command.Id<=0){Reply(command,"rejected","Use a new increasing command ID.");return;}
            lastId=command.Id;
            if(command.Op=="stop"){Reply(command,"stopped");stop();return;}
            if(command.Op=="observe")
            {
                Observe(command,world,map);
                return;
            }
            if(command.Op=="loot-end")
            {
                activity.Loot.End();
                Reply(command,"confirmed");
                return;
            }
            if(command.Op is not ("walk" or "pickup"))activity.Loot.End();
            if(command.Op=="close"){world.DismissDialogue();world.DismissShop();world.DismissBank();world.DismissSkillTrainer();Reply(command,"closed");return;}
            if(!world.Entered || world.TransitionPending || world.Player is not {} player)
            {Reply(command,"rejected","World is not ready.",reasonCode:"scene-not-ready");return;}
            if((command.MinFightHp is not null || command.CombatReserveHp is not null)
                && (command.MinFightHp is not {} entry || command.CombatReserveHp is not {} reserve
                    || entry<Math.Ceiling(player.MaxHp*.25) || entry>player.MaxHp || reserve<Math.Ceiling(player.MaxHp*.10) || reserve>=entry))
            {Reply(command,"rejected","Invalid hunt health limits.",reasonCode:"health-policy-invalid");return;}
            if(player.MaxHp<=0 || player.Hp<=0 || command.Op is not ("sit" or "stand" or "walk" or "use-scroll" or "use-heal" or "equip" or "recover" or "quest-journal" or "quest-history") && player.Hp<HealthFloor(command,player))
            {Reply(command,"stopped","Health below the playtest floor.",reasonCode:player.Hp<=0?"player-dead":"health-low");return;}
            if(command.MapId!=world.CurrentMapId){Reply(command,"rejected","Action requires the currently observed mapId.",new {mapId=world.CurrentMapId,requestedMapId=command.MapId},reasonCode:"map-changed");return;}
            if(world.InventoryUnsupported){Reply(command,"rejected","Inventory is unverified; reconnect before acting.",reasonCode:"inventory-unverified");return;}
            if(command.EmergencyMeleeDefinitions is not null && !ConfigureEmergencyMelee(world,command))
            {Reply(command,"rejected","Emergency melee requires explicit allowed definitions and owned melee gear.");return;}
            if(command.ToolAttackIntervalMs is {} cadence && (command.Op is not ("gather" or "mine") || !PlaytestGatherCadence.Valid(cadence)))
            {Reply(command,"rejected","Tool cadence must respect shared attack readiness (600–3000 ms).",reasonCode:"gather-cadence-invalid");return;}
            if(world.StatSpendPending || world.EquipmentPending || world.MovePending || world.PosturePending || world.Harvest.Pending || world.PendingPickup is not null)
            {Reply(command,"busy","A shared-engine action is pending.",new {world.MovePending,world.EquipmentPending,world.PosturePending,harvestPending=world.Harvest.Pending},reasonCode:"engine-busy");return;}
            if(command.Op=="recover")
            {ReplyRecovery(command,world,map,now);return;}
            if(command.Op=="mine" || command.MiningLure)
                miningResumeHp=command.MiningResumeHp ?? (command.MiningLure?command.MinFightHp:null);
            var isMining=false;
            if(command.Op=="mine")
            {
                if(command.Target is not {} node || map.ResourceById(node) is not {} rock || !(command.ResourceTypes??[3]).Contains(rock.Type)
                    || command.X is not {} mx || command.Y is not {} my || Math.Abs(mx-rock.X)+Math.Abs(my-rock.Y)!=1)
                {Reply(command,"rejected","Choose an observed ore node and a cardinal approach.");return;}
                if(world.ResourceDepleted(node))
                {Reply(command,"rejected","Ore is explicitly depleted; no approach or harvest sent.",reasonCode:"resource-depleted");return;}
                if(MiningNodeGuarded(world,map,mx,my))
                {Reply(command,"blocked","Guardian can reach mining attack range too soon.",reasonCode:"mining-node-guarded");return;}
                activity.Mining.Route.Begin(world.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).Select(n=>(n.X,n.Y)));
                isMining=true;
                command=command with {Op="walk",Direction=rock.Y>my?0:rock.X<mx?1:rock.Y<my?2:3};
            }
            if(command.Op=="gather-ground")
            {
                if(command.ThreatRadius is not >=8 or >20 || command.Target is not {} groundId
                    || world.GroundItems.FirstOrDefault(i=>i.Id==groundId) is not {} drop
                    || drop.ItemId!=command.Index || GroundResourceKey(world,drop)!=command.Key
                    || command.X is not {} gx || command.Y is not {} gy || Math.Abs(gx-drop.X)+Math.Abs(gy-drop.Y)>1)
                {Reply(command,"rejected","Fresh ground identity and adjacent safe destination required.",reasonCode:"ground-stale");return;}
                command=command with {Op="walk",GroundCollection=true};
            }
            if(command.GroundCollection && (command.Op is not ("walk" or "face" or "collect") || command.ThreatRadius is not >=8 or >20))
            {Reply(command,"rejected","Invalid guarded ground route.");return;}
            if(command.HandCollection && !PlaytestGatherSafety.IsBudgetedHand(command.Op,command.ResourceTypes,command.GatherReserveHp))
            {Reply(command,"rejected","Explicit hand resource types and positive reserve required.");return;}
            activity.Begin(command,isMining);startMap=world.CurrentMapId;lastHp=player.Hp;lastMaxHp=player.MaxHp;startJournal=world.QuestJournal;
            startQuestHistory=world.QuestHistory;startDialogue=world.QuestDialogue;
            startQuestTask=world.LastQuestTaskNotice;startQuestUpdate=world.LastQuestUpdate;
            gatherAttackBaseline=world.AttackPacketsSent;
            refreshBaseline=world.WorldRefreshRequestsSent;
            startHarvest=world.ConfirmedHarvest;startPickup=world.ConfirmedPickup;startDrop=world.ConfirmedDrop;pickupRequestObserved=false;
            startLockerWireRevision=world.LockerWireRevision;startObjectRequestRevision=world.QuestObjectRequestRevision;startChestOpenRevision=world.ChestOpenRequestRevision;
            startExperience=world.Experience;
            activity.Movement.OriginX=player.X;activity.Movement.OriginY=player.Y;
            started=now;deadline=now+(command.Op=="walk"?120000:command.Op=="gather"?35000:command.Op=="fight"?60000:20000);steps=0;nextStep=0;sent=false;
        }
        var c=activity.Command!;
        if(activity.Mining.Sequence && c.Op=="walk" && world.CurrentMapId==startMap && !world.TransitionPending && !world.MovePending && now>=nextStep
            && world.Player is {} sidePlayer && (activity.Movement.ExpectedX is null || (sidePlayer.X,sidePlayer.Y)==(activity.Movement.ExpectedX,activity.Movement.ExpectedY)))
        {RefreshMiningSide(world,map,now);c=activity.Command!;}
        if(world.DashPending && world.DashOutcome==WorldActionOutcome.Uncertain){Finish(world,map,"unconfirmed",world.SkillUseStatus,reasonCode:"dash-unconfirmed");return;}
        if(now>=deadline && c.Op=="walk" && (now-lastDamage<10000 || Threatened(world)))deadline=now+10000;
        if(now>=deadline && c.Op=="fight" && c.HuntContinuation && !world.TransitionPending && world.CurrentMapId==startMap && !world.MovePending && !world.PosturePending)
        {Finish(world,map,"target-stalled","Bounded pursuit ended; defer target and replan.");return;}
        if(c.Op=="refresh" && sent && world.WorldRefreshRequestsSent>refreshBaseline)
        {Finish(world,map,"attempted","World refresh sent; observe the rebuilt server state.");return;}
        if(now>=deadline){world.CancelMovementIntent();world.Harvest.Cancel();Finish(world,map,"unconfirmed",c.Op=="gather"?"Bounded tool input ended without a confirmed reward.":"Action timed out; no retry was sent.");return;}
        if(c.Op=="use-scroll" && sent && (!world.Entered || world.TransitionPending || world.Player is null))return;
        if(c.Op!="use-scroll" && (world.CurrentMapId!=startMap || world.TransitionPending))
        {world.CancelMovementIntent();world.Harvest.Cancel();Finish(world,map,"stopped","Map changed; observe before continuing.",reasonCode:"map-changed");return;}
        if(world.Player is not {} p){Finish(world,map,"stopped","Player state unavailable.",reasonCode:"scene-not-ready");return;}
        if(activity.Mining.Sequence && c.Op=="walk" && world.Player is {} approachingMiner && (approachingMiner.X,approachingMiner.Y)!=(c.X,c.Y) && c.Target is {} guardedId && map.ResourceById(guardedId) is {} guardedRock && MiningNodeGuarded(world,map,c.X!.Value,c.Y!.Value))
        {world.CancelMovementIntent();world.Harvest.Cancel();Finish(world,map,"blocked","Guardian approach to mining attack range became too short.",reasonCode:"mining-node-guarded");return;}
        if(c.GroundCollection && (p.Hp<Math.Ceiling(p.MaxHp*.95) || ObservedHealthLoss.Between(lastHp,lastMaxHp,p.Hp,p.MaxHp)>0
            || !GroundResourceClear(world,p.X,p.Y,c.ThreatRadius!.Value)))
        {world.CancelMovementIntent();Finish(world,map,"stopped","Ground collection danger changed.",reasonCode:"ground-danger");return;}
        if(c.GroundCollection && c.Op is ("walk" or "pickup") && c.Target is {} groundTarget && !sent
            && (world.GroundItems.FirstOrDefault(i=>i.Id==groundTarget) is not {} liveDrop || GroundResourceKey(world,liveDrop)!=c.Key))
        {world.CancelMovementIntent();Finish(world,map,"rejected","Ground identity changed; no pickup replayed.",reasonCode:"ground-stale");return;}
        var budgetedMining=activity.Mining.Sequence && c.GatherReserveHp is not null || c.HandCollection;
        if(p.Hp<=0 || c.HandCollection && PlaytestGatherSafety.HandInterrupted(p.Hp,lastHp) || (c.Op=="gather" || budgetedMining) && PlaytestGatherSafety.ShouldStop(p.Hp,lastHp,p.MaxHp,c.GatherReserveHp,largestHit)
            || !budgetedMining && c.Op is not ("sit" or "stand" or "walk" or "fight" or "gather" or "use-scroll" or "use-heal") && (ObservedHealthLoss.Between(lastHp,lastMaxHp,p.Hp,p.MaxHp)>0 || c.Op is not ("equip" or "quest-journal" or "quest-history") && p.Hp<HealthFloor(c,p)))
        {world.CancelMovementIntent();world.Harvest.Cancel();Finish(world,map,"stopped","Incoming damage or low health.",reasonCode:p.Hp<=0?"player-dead":"health-low");return;}
        lastHp=p.Hp;
        lastMaxHp=p.MaxHp;
        switch(c.Op)
        {
            case "refresh":
                if(!sent)
                {
                    if(!SeparatedFromHuntThreats(world,map,now) || now-lastDamage<3000)
                    {Finish(world,map,"rejected","World refresh requires quiet settled safety.");break;}
                    sent=world.RequestWorldRefresh();
                    if(!sent)Finish(world,map,"rejected","World refresh unavailable or still cooling down.");
                }
                break;
            case "collect":
                if(c.HandCollection)
                {
                    var handSteps=PlaytestMiningThreats.AttackSteps(map,world.Doors,p.X,p.Y,RetreatThreats(world).Select(n=>(n.X,n.Y)).ToArray());
                    if(!sent && !PlaytestGatherSafety.CanStartHand(handSteps) || sent && PlaytestGatherSafety.HandGuardianClosing(handSteps))
                    {
                        world.Harvest.Cancel();
                        Finish(world,map,sent?"stopped":"rejected","Guardian can reach the collector before the challenge completes.",reasonCode:"collection-node-guarded");return;
                    }
                }
                if(!sent)
                {
                    sent=c.Target is {} resource && map.ResourceById(resource) is {Type:>=0 and <=2} && world.RequestCollection(resource);
                    if(!sent)Finish(world,map,"rejected","Choose an available hand-collection node within one tile on the current map.");
                }
                else if(world.ConfirmedHarvest is {} collected && !ReferenceEquals(collected,startHarvest) && collected.ResourceId==c.Target)
                    Finish(world,map,"confirmed",$"Collected 1x {Name(collected.Descriptor.ItemId)}");
                else if(!world.Harvest.Pending)
                    Finish(world,map,"unconfirmed",world.GatheringIssue??"Collection ended without a confirmed reward. No retry was sent.");
                break;
            case "fill-water":
                if(!sent)
                {
                    var bucket=world.Inventory?.Entries.FirstOrDefault(e=>e.ItemId==46 && e.Descriptor is {} d && ItemKey(d)==c.Key)?.Descriptor;
                    sent=c.X is {} wx && c.Y is {} wy && bucket is not null && world.RequestWaterFill(wx,wy,bucket);
                    if(!sent)Finish(world,map,"rejected","Select one owned empty bucket and an adjacent type64 water source.");
                }
                else if(!world.WaterPending)Finish(world,map,world.WaterResult is not null?"confirmed":"unconfirmed",world.WaterStatus);
                break;
            case "collect-npc":
                if(!sent)
                {
                    if(c.Target is not {} npcId || c.Index is not >0 ||
                        world.Npcs.FirstOrDefault(n=>n.Id==npcId && n.DiedMilliseconds is null) is not {} collectible ||
                        !npcs.IsCollectibleNpc(collectible.DefinitionId))
                    {
                        Finish(world,map,"rejected","Select a visible collectible NPC and the active quest ID.");
                        break;
                    }
                    var issue=world.RequestNpcCollection(npcId,npcs.Name(collectible.DefinitionId)??"creature");
                    sent=issue is null;
                    if(!sent)Finish(world,map,"rejected",issue);
                }
                else if((world.LastQuestTaskNotice is {} task && !ReferenceEquals(task,startQuestTask) && task.QuestId==c.Index)
                        || (world.LastQuestUpdate is {} update && !ReferenceEquals(update,startQuestUpdate) && update.QuestId==c.Index))
                    Finish(world,map,"confirmed","Server reported progress for the selected quest.");
                break;
            case "chest-open":
                if(!sent)
                {
                    sent=c.X is {} cx && c.Y is {} cy && map.TileTypes.GetValueOrDefault((cx,cy))==67
                        && world.RequestChestOpen(cx,cy);
                    if(!sent)Finish(world,map,"rejected","Select an eligible chest adjacent to the player on the current map.");
                }
                else if(world.ChestOpenRequestRevision>startChestOpenRevision)
                    Finish(world,map,"attempted","One chest opening written. Inspect server chest, quest and inventory outcomes separately.");
                break;
            case "chest-take":
                if(!sent)
                {
                    var entry=world.Chest?.Entries.FirstOrDefault(e=>e.Descriptor.ItemId==c.Target && ChestEntryKey(world,e)==c.Key);
                    sent=c.Key is not null && c.Target is not null && c.Index is >0 && entry is not null
                        && world.RequestChestTransfer(entry.Descriptor,c.Index.Value,take:true);
                    if(!sent)Finish(world,map,"rejected","Select a fresh whole chest stack while adjacent to the open chest.");
                }
                else if(!world.ChestPending)
                    Finish(world,map,world.ChestOutcome==WorldActionOutcome.Confirmed && world.ChestStatus=="Items taken."?"confirmed":"unconfirmed",world.ChestStatus);
                break;
            case "quest-object":
                if(!sent)
                {
                    sent=c.X is {} ox && c.Y is {} oy && map.TileTypes.GetValueOrDefault((ox,oy)) is 60 or 61
                        && world.RequestQuestObject(ox,oy);
                    if(!sent)Finish(world,map,"rejected","Select a supported quest object within one tile on the current map.");
                }
                else if(world.QuestObjectRequestRevision>startObjectRequestRevision)
                    Finish(world,map,"attempted","One quest-object request written. Observe quest, inventory and reward outcomes separately.");
                break;
            case "skill-trainer":
                if(!sent)
                {
                    sent=c.Target is {} trainer && world.RequestSkillTrainer(trainer);
                    if(!sent)Finish(world,map,"rejected","Trainer unavailable.");
                }
                else if(!world.SkillTrainerPending && !world.SkillsPending)
                    Finish(world,map,world.SkillTrainer is not null?"received":"unconfirmed",world.SkillTrainerStatus);
                break;
            case "learn-skill":
                if(!sent)
                {
                    var offer=world.SkillTrainer?.Offers.FirstOrDefault(o=>o.SkillId==c.Target && c.Key==Key(new {world.SceneRevision,world.CurrentMapId,world.SkillTrainer.Context,offer=o}));
                    sent=offer is not null && world.RequestLearnSkill(offer);
                    if(!sent)Finish(world,map,"rejected","Fresh eligible trainer offer required.");
                }
                else if(!world.SkillLearningPending)
                    Finish(world,map,world.SkillLearningSucceeded?"confirmed":"unconfirmed",world.SkillTrainerStatus);
                break;
            case "use-skill":
                if(!sent)
                {
                    sent=c.Target is {} skill && world.RequestSkill(skill);
                    if(!sent)Finish(world,map,"rejected","Owned ready skill required.");
                }
                else if(world.PendingSkillUse is null && !world.SkillsPending)
                    Finish(world,map,"attempted",world.SkillUseStatus);
                break;
            case "skills":
                if(!sent)
                {
                    sent=world.RequestSkills();
                    if(!sent)Finish(world,map,"rejected","Skills are unavailable right now.");
                }
                else if(!world.SkillsPending)
                    Finish(world,map,world.Skills is not null && world.SkillsStatus is null?"received":"unconfirmed",world.SkillsStatus??"Skills refreshed.");
                break;
            case "quest-abandon":
                if(!sent)
                {
                    var entry=world.QuestJournal?.Entries.FirstOrDefault(q=>q.QuestId==c.Target && q.StateId==c.Index);
                    if(entry is null || c.Key!=Key(new {world.SceneRevision,world.CurrentMapId,entry}))
                    {Finish(world,map,"rejected","Fresh quest identity, state and abandonment key required.");break;}
                    sent=world.RequestAbandonQuest(entry.QuestId,entry.StateId);
                    if(!sent)Finish(world,map,"rejected",world.QuestJournalStatus??"Shared engine refused quest abandonment.");
                }
                else if(world.PendingAbandonQuestId is null)
                    Finish(world,map,!ReferenceEquals(world.QuestJournal,startJournal) && world.QuestJournal is {} journal
                        && !journal.Entries.Any(q=>q.QuestId==c.Target)?"confirmed":"unconfirmed",world.QuestJournalStatus);
                break;
            case "quest-journal":
                if(!sent)
                {
                    // Automatic quest notifications can already own this read.
                    // Join its next authoritative snapshot instead of rejecting
                    // the observer or sending a duplicate journal request.
                    sent=world.QuestJournalPending || world.RequestJournal();
                    if(!sent)Finish(world,map,"rejected","Quest journal is unavailable right now.");
                }
                else if(!ReferenceEquals(world.QuestJournal,startJournal) && world.QuestJournal is not null)
                    Finish(world,map,"received","Quest journal refreshed.");
                break;
            case "waypoints":
                if(!sent)
                {
                    world.CloseWaypoints();
                    sent=world.OpenWaypoints();
                    if(!sent)Finish(world,map,"rejected","Waypoint directory is unavailable right now.");
                }
                else if(!world.WaypointPending)
                    Finish(world,map,world.Waypoints is not null?"received":"unconfirmed",world.WaypointStatus);
                break;
            case "quest-history":
                if(!sent)
                {
                    sent=world.RequestQuestHistory();
                    if(!sent)Finish(world,map,"rejected","Completed quest history is unavailable right now.");
                }
                else if(!world.QuestHistoryPending && !ReferenceEquals(world.QuestHistory,startQuestHistory))
                    Finish(world,map,"received","Completed quest history refreshed.");
                else if(!world.QuestHistoryPending && world.QuestHistoryStatus is not null)
                    Finish(world,map,"unconfirmed",world.QuestHistoryStatus);
                break;
            case "inspect-self":
                if(!sent)
                {
                    sent=world.Player is {} self && world.RequestPaperdoll(self.Id);
                    if(!sent)Finish(world,map,"rejected","Own profile inspection is unavailable.");
                }
                else if(world.Paperdoll?.PlayerId==world.Player?.Id && now-started>=500)
                    Finish(world,map,"received","Own profile observed; inspect class and attributes.");
                break;
            case "quest-class":
                if(!sent)
                {
                    if(Threatened(world) || now-lastDamage<3000)
                    {Finish(world,map,"rejected","Class selection requires safety.");break;}
                    sent=world.QuestClassOffer is {} offer && c.Target is {} selectedClass
                        && c.Key==Key(new {world.SceneRevision,world.CurrentMapId,offer,current=world.ConfirmedClassId})
                        && world.RequestQuestClass(selectedClass);
                    if(!sent)Finish(world,map,"rejected","Fresh offered class choice required.");
                }
                else if(world.ConfirmedClassId==c.Target)
                    Finish(world,map,"confirmed","Requested class confirmed by own profile.");
                break;
            case "train-stat":
                if(!sent)
                {
                    if(c.Attribute is null || !Enum.TryParse<CharacterAttribute>(c.Attribute,out var attribute)
                        || !Enum.IsDefined(attribute) || attribute.ToString()!=c.Attribute
                        || c.Key!=TrainingKey(world))
                    {Finish(world,map,"rejected","Specify a raw attribute and fresh training key.");break;}
                    if(Threatened(world) || now-lastDamage<10000)
                    {Finish(world,map,"rejected","Training requires safety away from combat.");break;}
                    if(!world.RequestStatPoint(attribute))
                    {Finish(world,map,"rejected","Shared engine refused training.");break;}
                    sent=true;
                }
                else if(world.StatSpendUnconfirmed)
                    Finish(world,map,"unconfirmed",world.StatSpendStatus);
                else if(!world.StatSpendPending)
                    Finish(world,map,world.StatSpendStatus==Enum.Parse<CharacterAttribute>(c.Attribute!).IncreaseMessage()?"confirmed":"unconfirmed",world.StatSpendStatus);
                break;
            case "sit": case "stand":
                var desired=c.Op=="sit";
                var chair=c.X is not null || c.Y is not null;
                if(chair && (!desired || c.X is null || c.Y is null))
                {Finish(world,map,"rejected","Chair sitting requires both x and y.");break;}
                if(!sent && !chair && !c.Reconcile && p.Sitting==desired){Finish(world,map,"confirmed",desired?"Sitting.":"Standing.");break;}
                if(sent && !world.PosturePending)
                {
                    var matches=p.Sitting==desired && (!chair || p.ChairSitting && p.X==c.X && p.Y==c.Y);
                    Finish(world,map,world.PostureStatus is null && matches?"confirmed":"unconfirmed",world.PostureStatus ?? (desired?"Sitting.":"Standing."));break;
                }
                if(!sent)
                {
                    if(chair)
                    {
                        sent=world.RequestChairSit(c.X!.Value,c.Y!.Value);
                        if(!sent)Finish(world,map,"rejected","Chair is not available from the current position.");
                    }
                    else sent=world.RequestSit(desired,reconcile:c.Reconcile);
                }
                break;
            case "walk":
                if(c.X is not {} x || c.Y is not {} y || x<0 || y<0 || x>=map.Width || y>=map.Height)
                {Finish(world,map,"rejected","Specify a destination within this map.");break;}
                var returningToHold=c.TravelOnly && c.DefensivePosition && !c.DirectStep && !c.UseDash
                    && !manualControl && !miningTelemetry && emergencyMeleeMap==world.CurrentMapId
                    && emergencyMeleeDefinitions.Count>0;
                // A hit must never cancel an escape step. Keep the objective unless
                // the remaining health cannot cover two observed hits or the reserve.
                if(!budgetedMining && p.Hp<(c.CombatReserveHp is {} reserve?RetreatThreatRules.ActiveHealthFloor(reserve,returningToHold?largestHit:0,lastHit,now-lastDamage):PlaytestMovementRecovery.TravelHealthFloor(HealthFloor(c,p),lastHit,now-lastDamage)) && (Threatened(world) || now-lastDamage<3000))
                {Finish(world,map,"stopped","Health reserve reached; retreating.",reasonCode:"route-health-reserve");break;}
                if((p.X,p.Y)==(x,y)){Finish(world,map,"arrived");break;}
                // A quest/inventory reward can refresh journal or EXP while leaving a
                // pickup. Keep the explicit destination; shared scene/input locks,
                // health, collision and movement confirmation still govern each step.
                if(world.DashPending || world.MovePending || now<nextStep)break;
                if(activity.Movement.ExpectedX is not null)
                {
                    if(p.X!=activity.Movement.ExpectedX || p.Y!=activity.Movement.ExpectedY)
                    {
                        if(PlaytestMovementRecovery.SettledConveyorDisplacement(
                            activity.Movement.StepOriginX,activity.Movement.StepOriginY,
                            activity.Movement.ExpectedX.Value,activity.Movement.ExpectedY!.Value,
                            p.X,p.Y,world.MovePending,now-activity.Movement.StepRequestedAt,
                            map.TileTypes.GetValueOrDefault((activity.Movement.StepOriginX,activity.Movement.StepOriginY)),
                            map.TileTypes.GetValueOrDefault((activity.Movement.ExpectedX.Value,activity.Movement.ExpectedY.Value))))
                        {
                            idleNotBefore=Math.Max(idleNotBefore,now+1000);
                            Finish(world,map,"displaced","Conveyor changed the confirmed position; replan from the observation.",
                                movement:new {cause="conveyor-displacement",settled=true,mapId=world.CurrentMapId,x=p.X,y=p.Y,
                                    attemptedX=activity.Movement.ExpectedX,attemptedY=activity.Movement.ExpectedY},reasonCode:"conveyor-displacement");
                            break;
                        }
                        // A fresh own-player snapshot can resolve a refused move at
                        // its original position. Do not wait the full route budget
                        // or replay the step after that bounded reconciliation window.
                        if(now-activity.Movement.StepRequestedAt>=7000)
                        {
                            object? settled=!Threatened(world) && now-lastDamage>=3000
                                ?new {cause="position-refused",settled=true,mapId=world.CurrentMapId,x=p.X,y=p.Y,attemptedX=activity.Movement.ExpectedX,attemptedY=activity.Movement.ExpectedY}:null;
                            // Pending movement has settled at its actual origin. Nearby
                            // threats change recovery policy, not this collision evidence.
                            if(activity.Movement.ExpectedX is {} ex && activity.Movement.ExpectedY is {} ey && PlaytestMovementRecovery.SettledAtOrigin(
                                activity.Movement.StepOriginX,activity.Movement.StepOriginY,ex,ey,p.X,p.Y,world.MovePending))
                            {
                                emergencyRoute.RefusedStep(p.X,p.Y,ex,ey,now,60000);
                                ReconcileRefusedPosture(world,ex,ey);
                                if(activity.Mining.Sequence)output(JsonSerializer.Serialize(new {status="mining-route-refused",map=world.CurrentMapId,
                                    x=p.X,y=p.Y,attemptedX=ex,attemptedY=ey,settled=true}));
                            }
                            Finish(world,map,"blocked","Movement did not reach the requested tile; reconcile before replanning.",movement:settled,reasonCode:"position-refused");
                        }
                        break;
                    }
                    if(activity.Mining.Sequence && steps%8==0)
                        output(JsonSerializer.Serialize(new {status="mining-route-progress",node=c.Target,x=p.X,y=p.Y,targetX=x,targetY=y,steps,reversals=activity.Movement.Reversals,seconds=(now-started)/1000.0}));
                    activity.Movement.ExpectedX=activity.Movement.ExpectedY=null;
                }
                // Ordinary travel can wait for a moving blocker without sending
                // a speculative step. Safety checks and the action deadline still run.
                var approachingOccupiedBed=c.Section=="bed-approach" && c.TravelOnly && !c.UseDash && world.IsWalkOccupied(x,y);
                if(approachingOccupiedBed && Math.Abs(p.X-x)+Math.Abs(p.Y-y)==1)
                {Finish(world,map,"blocked","A creature occupies the bed approach.",reasonCode:"bed-approach-occupied");break;}
                if(!approachingOccupiedBed && !activity.Mining.Sequence && !c.MiningLure && (c.MinFightHp is null || c.TravelOnly) && world.IsWalkOccupied(x,y))
                {
                    if(returningToHold && (InMeleeRange(world,map) || now-lastDamage<3000))
                        Finish(world,map,"blocked","Defensive position occupied under pressure.",reasonCode:"route-unreachable");
                    else nextStep=now+100;
                    break;
                }
                if(steps>=256 && now-lastDamage>10000 && !Threatened(world)){Finish(world,map,"stopped","256-step action limit reached.");break;}
                var threats=world.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).ToArray();
                var liveGuards=threats.Select(n=>(n.X,n.Y)).ToArray();
                bool Walkable(int fx,int fy,int tx,int ty)=>(c.MinFightHp is not null && !c.TravelOnly
                    ? CanHuntStep(world,map,fx,fy,tx,ty)
                    : (!world.IsWalkOccupied(tx,ty) || approachingOccupiedBed && tx==x && ty==y) && CanTravelStep(world,map,fx,fy,tx,ty,planDoorOpening:true)
                        && (!IsHuntPortal(map,tx,ty) || map.PortalAt(tx,ty) is {IsOrdinaryDoor:true,DestinationMapId:0} || (tx==x && ty==y)))
                    && (!returningToHold || Math.Abs(tx-p.X)+Math.Abs(ty-p.Y)>3
                        || (tx,ty)==(x,y) && PlaytestRestSite.HasSingleApproach(map,world.Doors,x,y)
                        || PlaytestEmergencyMelee.ClearReturnStep(tx,ty,liveGuards))
                    && (!(activity.Mining.Sequence || c.MiningLure) || PlaytestMiningThreats.ClearOfMelee(tx,ty,liveGuards))
                    && (!c.GroundCollection || GroundResourceClear(world,tx,ty,c.ThreatRadius!.Value) && !IsHuntPortal(map,tx,ty))
                    && (!c.HandCollection || !IsHuntPortal(map,tx,ty) && PlaytestMiningThreats.ClearOfMelee(tx,ty,RetreatThreats(world).Select(n=>(n.X,n.Y)).ToArray()));
                // A moving soft-cost field can reverse an otherwise valid route
                // at every tick, repeatedly boarding the same conveyor loop.
                activity.Movement.TravelThreats ??= threats.Select(n=>(n.X,n.Y)).ToArray();
                int Exposure(int tx,int ty)
                {
                    var cost=PlaytestMapHazards.Exposure(map,tx,ty);
                    // Freeze soft costs for this approach. Recomputing them
                    // each step makes routes flip as pursuing enemies move.
                    if(activity.Mining.Sequence)return activity.Mining.Route.Cost(tx,ty);
                    foreach(var n in activity.Movement.TravelThreats)cost+=Math.Max(0,7-Math.Abs(n.X-tx)-Math.Abs(n.Y-ty))*8;
                    return cost;
                }
                var filteredTiles=0;
                var direction=c.DirectStep
                    ?PlaytestRoute.DirectDirection(p.X,p.Y,x,y,Walkable)
                    :activity.Mining.Sequence
                    ?PlaytestMiningRoute.NextDirection(map.Width,map.Height,p.X,p.Y,x,y,Walkable,Exposure,liveGuards,out filteredTiles)
                    :PlaytestRoute.NextDirection(map.Width,map.Height,p.X,p.Y,x,y,Walkable,Exposure);
                if(activity.Mining.Sequence && filteredTiles>0 && activity.Movement.FilterReports++<8)
                    output(JsonSerializer.Serialize(new {status="mining-route-filtered",node=c.Target,x=p.X,y=p.Y,targetX=x,targetY=y,filteredTiles,direction}));
                if(direction is not {} d)
                {
                    Finish(world,map,"blocked","No supported route.",reasonCode:"route-unreachable");break;
                }
                if(c.UseDash && !c.DirectStep && !c.MiningLure && p.Direction==d && world.CanUseSkill(6) && world.DashClearDistance(6)==2
                    && PlaytestRoute.CanDash(p.X,p.Y,d,2,x,y,
                        (fx,fy,tx,ty)=>Walkable(fx,fy,tx,ty) && !IsHuntPortal(map,fx,fy) && !IsHuntPortal(map,tx,ty),
                        (fx,fy)=>PlaytestRoute.NextDirection(map.Width,map.Height,fx,fy,x,y,Walkable,Exposure))
                    && world.RequestSkill(6))
                {
                    activity.Movement.StepOriginX=p.X;activity.Movement.StepOriginY=p.Y;
                    activity.Movement.ExpectedX=p.X+(d==1?-2:d==3?2:0);activity.Movement.ExpectedY=p.Y+(d==2?-2:d==0?2:0);
                    activity.Movement.StepRequestedAt=now;nextStep=now+100;steps+=2;
                    output(JsonSerializer.Serialize(new {status="route-dash",map=world.CurrentMapId,x=p.X,y=p.Y,targetX=activity.Movement.ExpectedX,targetY=activity.Movement.ExpectedY}));
                    break;
                }
                if(returningToHold ? world.RequestMoveWithReadyTick(d) : world.RequestMove(d))
                {
                    if(activity.Mining.Sequence && activity.Movement.Direction is {} previous && (previous+2)%4==d)activity.Movement.Reversals++;
                    activity.Movement.Direction=d;
                    if(activity.Mining.Sequence)activity.Mining.Route.Depart(p.X,p.Y);
                    activity.Movement.StepOriginX=p.X;activity.Movement.StepOriginY=p.Y;
                    activity.Movement.ExpectedX=p.X+(d==1?-1:d==3?1:0);activity.Movement.ExpectedY=p.Y+(d==2?-1:d==0?1:0);
                    activity.Movement.StepRequestedAt=now;nextStep=now+300;steps++;
                }
                break;
            case "fight":
                Fight(world,map,c,now);break;
            case "face":
                if(c.Direction is not (>=0 and <=3)){Finish(world,map,"rejected","Direction must be 0–3.");break;}
                if(sent && p.Direction==c.Direction){Finish(world,map,"sent","Facing is locally presented; remote confirmation is separate.");break;}
                if(!sent)sent=world.RequestFace(c.Direction.Value);
                break;
            case "refresh-world":
                if(!sent)
                {
                    startRefreshRequests=world.WorldRefreshRequestsSent;
                    sent=world.RequestWorldRefresh();
                    if(!sent)Finish(world,map,"rejected","Settled session and refresh cooldown required.");
                }
                else if(world.WorldRefreshRequestsSent>startRefreshRequests)Finish(world,map,"sent","Refresh requested; inspect fresh server responses independently.");
                else if(!world.WorldRefreshPending)Finish(world,map,"unconfirmed","Refresh canceled before sending.");
                break;
            case "giftbox-browse":
                if(!sent){sent=world.RequestGiftBox();if(!sent)Finish(world,map,"rejected","Settled session required for Gift Box.");}
                else if(!world.GiftBoxPending)Finish(world,map,world.GiftBox is not null?"received":"unconfirmed",world.GiftBoxStatus);
                break;
            case "giftbox-claim":
                if(!sent)
                {
                    var entry=world.GiftBox?.Entries.SingleOrDefault(e=>ItemKey(e.Item)==c.Key && e.Item.ItemId==c.Target);
                    sent=entry is not null && c.Index is {} amount && world.RequestGiftClaim(world.GiftBox!,entry.Item,amount);
                    if(!sent)Finish(world,map,"rejected","Fresh exact Gift Box item identity and quantity required.");
                }
                else if(!world.GiftBoxPending)Finish(world,map,world.GiftClaimed is not null?"confirmed":"unconfirmed",world.GiftBoxStatus);
                break;
            case "auction-own":
                if(!sent){sent=world.RequestOwnAuctions();if(!sent)Finish(world,map,"rejected","Settled session required to read your listings.");}
                else if(!world.OwnAuctionsPending)Finish(world,map,world.OwnAuctions is not null?"received":"unconfirmed",world.AuctionSaleStatus);
                break;
            case "auction-delist":
                if(!sent)
                {
                    sent=TryRequestAuctionDelist(world,c);
                    if(!sent)Finish(world,map,"rejected","Fresh delist key, exact listing ID and item ID required.");
                }
                else if(!world.AuctionSalePending && !world.OwnAuctionsPending)
                    Finish(world,map,!world.InventoryUnsupported && world.AuctionSaleStatus=="Listing removed and item return confirmed."
                        ?"confirmed":"unconfirmed",world.AuctionSaleStatus);
                break;
            case "auction-collect":
                if(!sent)
                {
                    sent=TryRequestAuctionCollect(world,c);
                    if(!sent)Finish(world,map,"rejected","Fresh sold-listing key, exact listing ID and item ID required.");
                }
                else if(!world.AuctionSalePending && !world.OwnAuctionsPending)
                    Finish(world,map,!world.InventoryUnsupported && world.AuctionSaleStatus=="Sale proceeds and balance confirmed."
                        ?"confirmed":"unconfirmed",world.AuctionSaleStatus);
                break;
            case "auction-sell":
                if(!sent)
                {
                    sent=TryRequestAuctionSale(world,c);
                    if(!sent)Finish(world,map,"rejected","Fresh seller item key, exact item ID and total fixed-lot price required.");
                }
                else if(!world.AuctionSalePending && !world.OwnAuctionsPending)
                    Finish(world,map,world.AuctionCreated is {} created && created.Item.ItemId==c.Target && created.Price==c.Index
                        && !world.InventoryUnsupported && world.AuctionSaleStatus=="Listing and inventory transfer confirmed."?"confirmed":"unconfirmed",world.AuctionSaleStatus);
                break;
            case "auction-buy":
                if(!sent)
                {
                    sent=world.Auction is {} auction && c.Key==Key(auction) && c.Target is {} listing && c.Index is {} price
                        && world.RequestAuctionBuy(auction,listing,price);
                    if(!sent)Finish(world,map,"rejected","Fresh auction key, exact listing ID and maximum total price required.");
                }
                else if(!world.AuctionMutationPending)Finish(world,map,world.AuctionPurchased?.Id==c.Target?(world.AuctionDeliveryConfirmed?"confirmed":"purchased"):"unconfirmed",world.AuctionPurchaseStatus);
                break;
            case "auction-browse":
                if(!sent)
                {
                    sent=c.Target is {} auctionItem && items.Find(auctionItem) is {} auctionAppearance && world.RequestAuctionBrowse(auctionItem,auctionAppearance.Type);
                    if(!sent)Finish(world,map,"rejected","A settled session and valid item query are required.");
                }
                else if(!world.AuctionPending)Finish(world,map,world.Auction is not null?"received":"unconfirmed",world.AuctionStatus);
                break;
            case "attack": case "gather":
                if(!sent)
                {
                    if(c.Op=="gather" && (map.GatheringTarget(p,items) is not {} resource || c.Target is {} chosen && chosen!=resource
                        || world.ResourceDepleted(resource)))
                    {Finish(world,map,"rejected","No available matching resource directly ahead.",reasonCode:c.Target is {} resourceId && world.ResourceDepleted(resourceId)?"resource-depleted":"resource-target-unavailable");break;}
                    sent=world.RequestAttack();
                    nextStep=now+PlaytestGatherCadence.Interval(c.ToolAttackIntervalMs);
                }
                else if(c.Op=="attack" && now-started>=800)Finish(world,map,"attempted","One attack requested; inspect damage outcomes.");
                else if(c.Op=="gather" && world.ConfirmedHarvest is {} reward && !ReferenceEquals(reward,startHarvest) && (c.Target is null || reward.ResourceId==c.Target))
                    Finish(world,map,"confirmed",$"Gathered 1x {Name(reward.Descriptor.ItemId)}");
                else if(c.Op=="gather" && now-started<25000 && now>=nextStep && !world.Harvest.AwaitingChallengeReply
                    && map.GatheringTarget(p,items) is {} target && (c.Target is null || target==c.Target)
                    && world.CanAttemptResource(target))
                {
                    // Default timing stays unchanged. Explicit bounded comparisons may use
                    // held-input cadence, never below shared readiness. A received
                    // challenge pauses swings until its reply settles.
                    if(world.RequestAttack())nextStep=now+PlaytestGatherCadence.Interval(c.ToolAttackIntervalMs);
                }
                break;
            case "equip":
                if(!sent)
                {
                    if(c.Key is null || world.Inventory?.Entries.Select(e=>e.Descriptor).FirstOrDefault(d=>d is not null && ItemKey(d)==c.Key) is not {} descriptor
                        || !world.RequestEquipOrdinary(descriptor,c.Index is {} slot ? (EquipmentSlot)slot : null))
                    {Finish(world,map,"rejected","Select an owned equipable item using its observed key and optional slot index.");break;}
                    sent=true;
                }
                else if(!world.EquipmentPending)Finish(world,map,world.EquipmentStatus=="Equipment updated."?"confirmed":"unconfirmed",world.EquipmentStatus);
                break;
            case "lucky-charm-open":
                if(!sent)
                {
                    if(c.Key is null || world.Inventory?.Entries.Select(e=>e.Descriptor).FirstOrDefault(d=>d is not null && ItemKey(d)==c.Key) is not {} charm
                        || items.Find(charm.ItemId)?.Type!=46 || !world.RequestUse(charm))
                    {Finish(world,map,"rejected","Select an owned Lucky Charm using its observed key.");break;}
                    sent=true;
                }
                else if(!world.LuckyCharmPending)
                    Finish(world,map,world.LuckyCharmVisible && world.LuckyCharm is not null?"received":"unconfirmed",world.LuckyCharmStatus);
                break;
            case "use-scroll":
                if(!sent)
                {
                    if(c.Key is null || world.Inventory?.Entries.Select(e=>e.Descriptor).FirstOrDefault(d=>d is not null && ItemKey(d)==c.Key) is not {} scroll
                        || items.Find(scroll.ItemId)?.Type!=4 || !world.RequestUse(scroll))
                    {Finish(world,map,"rejected","Select an owned travel scroll using its observed key.");break;}
                    sent=true;
                }
                else if(!world.ItemUsePending && !world.TransitionPending && world.Entered)
                    Finish(world,map,world.ItemUseStatus=="Item used." && !world.InventoryUnsupported && world.CurrentMapId!=startMap?"confirmed":"unconfirmed",world.ItemUseStatus);
                break;
            case "use-heal":
                var healing=world.Inventory?.Entries.Select(e=>e.Descriptor).FirstOrDefault(d=>d is not null && ItemKey(d)==c.Key);
                var healingDefinition=healing is null?null:items.Find(healing.ItemId);
                if(!sent)
                {
                    if(c.Key is null || healing is null || healingDefinition?.Type!=3)
                    {Finish(world,map,"rejected","Select an owned restorative item using its observed key.");break;}
                    if(c.Target is {} enemyId && (world.Player is not {} fighter
                        || PlaytestMapHazards.IsSpike(map,fighter.X,fighter.Y)
                        || world.Npcs.FirstOrDefault(n=>n.Id==enemyId) is not {} enemy
                        || c.PrimaryDefinitions?.Contains(enemy.DefinitionId)!=true
                        || enemy.DiedMilliseconds is not null || !CanResumeCreature(world,enemy)
                        || Math.Abs(enemy.X-fighter.X)+Math.Abs(enemy.Y-fighter.Y)>1
                        || fighter.MaxHp-fighter.Hp<200 || fighter.Sitting))
                    {
                        Finish(world,map,"skipped","Combat potion no longer needed or target unavailable.",reasonCode:"combat-heal-unavailable");
                        break;
                    }
                    if(itemCooldowns.Remaining(healingDefinition,now)>0)break;
                    restorativeDefinition=healingDefinition;
                    if(!world.RequestUse(healing))
                    {Finish(world,map,"rejected","Restorative item is not ready.");break;}
                    sent=true;
                }
                else if(!world.ItemUsePending)
                {
                    var confirmed=world.ItemUseStatus=="Item used." && !world.InventoryUnsupported;
                    if(confirmed)itemCooldowns.Confirmed(restorativeDefinition,now);
                    Finish(world,map,confirmed?"confirmed":"unconfirmed",world.ItemUseStatus);
                }
                break;
            case "use-cure":
                if(!sent)
                {
                    if(c.Key is null || world.Inventory?.Entries.Select(e=>e.Descriptor).FirstOrDefault(d=>d is not null && ItemKey(d)==c.Key) is not {} cure
                        || items.Find(cure.ItemId)?.Type!=32 || !world.RequestUse(cure))
                    {Finish(world,map,"rejected","Select an owned Cure Potion using its observed key.");break;}
                    sent=true;
                }
                else if(!world.ItemUsePending)
                    Finish(world,map,world.ItemUseStatus=="Item used." && !world.InventoryUnsupported?"confirmed":"unconfirmed",world.ItemUseStatus);
                break;
            case "unequip":
                if(!sent)
                {
                    if(c.Index is not {} slotIndex || slotIndex<0 || slotIndex>=15 || c.Target is not {} expectedId
                        || world.Equipment?.SlotDescriptors is not {} slots || slots[slotIndex].ItemId!=expectedId
                        || !world.RequestUnequip((EquipmentSlot)slotIndex,slots[slotIndex]))
                    {Finish(world,map,"rejected","Select the observed equipped item ID and slot index.");break;}
                    sent=true;
                }
                else if(!world.EquipmentPending)Finish(world,map,world.EquipmentStatus=="Equipment updated."?"confirmed":"unconfirmed",world.EquipmentStatus);
                break;
            case "pickup":
                if(sent && world.PendingPickup==c.Target)pickupRequestObserved=true;
                if(!sent)
                {
                    if(c.Target is not {} target || !world.RequestPickup(target)){Finish(world,map,"rejected","Item is unavailable or not adjacent.",movement:new {x=p.X,y=p.Y,target=c.Target,world.MovePending,world.GroundItemIssue,world.InventoryUnsupported,world.EquipmentPending,world.ItemUsePending,world.PendingPickup,world.CutsceneInputLocked,world.TransitionPending,item=world.GroundItems.FirstOrDefault(i=>i.Id==c.Target)},reasonCode:"pickup-unavailable");break;}
                    sent=true;
                }
                else if(world.ConfirmedPickup is {} pickup && pickup.GroundId==c.Target && !ReferenceEquals(pickup,startPickup))Finish(world,map,"confirmed",items.PickupMessage(pickup));
                else if(pickupRequestObserved && world.PendingPickup is null && world.PickupStatus is not null)
                    Finish(world,map,"unconfirmed",world.PickupStatus,reasonCode:"pickup-unconfirmed");
                break;
            case "transport":
                if(!sent){sent=c.Target is {} target && world.RequestTransport(target);if(!sent)Finish(world,map,"rejected","Visible transport NPC required.");}
                else if(world.Transport is not null)Finish(world,map,"received");
                else if(!world.TransportPending && world.TransportIssue is not null)Finish(world,map,"unsupported",world.TransportIssue);
                break;
            case "travel":
                if(!sent)
                {
                    sent=world.Transport is {} listing && c.Key==Key(new {listing,listing.SessionId}) && c.Index is {} index && world.RequestTravel(listing,index);
                    if(!sent)Finish(world,map,"rejected","Fresh supported transport option and sufficient tickets required.");
                }
                break;
            case "talk": case "shop":
                if(!sent)
                {
                    var npc=world.Npcs.FirstOrDefault(n=>n.Id==c.Target && n.DiedMilliseconds is null);
                    if(npc is null){Finish(world,map,"rejected","Visible living NPC required.");break;}
                    var route=NpcInteraction.Resolve(npcs,npc.DefinitionId,world.QuestJournal);
                    sent=c.Op=="shop"?world.RequestShop(npc.Id):world.RequestTalk(npc.Id,route.QuestId);
                    if(!sent)Finish(world,map,"rejected","This interaction is unavailable.");
                }
                else if(world.QuestDialogue is not null || world.Shop is not null)Finish(world,map,"received");
                else if(world.DialogueNotice is not null)Finish(world,map,"notice",world.DialogueNotice);
                break;
            case "quest-select":
                if(!sent)
                {
                    sent=world.QuestDialogue is {} offered && c.Key==Key(offered)
                        && c.Target is {} quest && world.RequestQuestSelection(quest);
                    if(!sent)Finish(world,map,"rejected","Select a quest from the fresh offered conversation.");
                }
                else if(world.QuestDialogue is {} selected && !ReferenceEquals(selected,startDialogue))
                    Finish(world,map,"received","Selected quest dialogue received.");
                break;
            case "reply":
                if(!sent){sent=world.QuestDialogue is {} dialogue && c.Key==Key(dialogue) && (c.Target is not null || dialogue.Choices.Count==0) && world.RequestQuestReply(c.Target);if(!sent)Finish(world,map,"rejected","Reply is not offered by this conversation.");}
                else if(world.QuestDialogue is not null || now-started>=1500)Finish(world,map,"sent","Observe the journal and rewards to verify quest progress.");
                break;
            case "craft":
                if(!sent){sent=c.Index is {} recipe && world.Shop is {} shop && recipe>=0 && recipe<shop.Recipes.Count
                    && c.Key==Key(new {shop.SessionId,recipe,value=shop.Recipes[recipe]}) && world.RequestShopCraft(recipe);if(!sent)Finish(world,map,"rejected","Recipe unavailable or missing materials.");}
                else if(!world.ShopPending)Finish(world,map,world.ShopStatus=="Craft complete."?"confirmed":"unconfirmed",world.ShopStatus);
                break;
            case "buy":
                if(!sent)
                {
                    var shop=world.Shop;
                    var offer=shop?.Items.FirstOrDefault(o=>o.ItemId==c.Target);
                    if(shop is null || offer is null || c.Index is not >0 || c.Key!=Key(new {shop.SessionId,offer})
                        || !world.RequestShopTrade(true,ItemDescriptor.Parse([..EoWire.Number(offer.ItemId,2),1,1,1,1,1,1,1,1]),c.Index.Value))
                    {Finish(world,map,"rejected","Select a fresh merchant purchase offer and affordable positive quantity.");break;}
                    sent=true;
                }
                else if(!world.ShopPending)Finish(world,map,world.ShopStatus=="Purchase complete."?"confirmed":"unconfirmed",world.ShopStatus);
                break;
            case "drop":
                if(!sent)
                {
                    var entry=world.Inventory?.Entries.FirstOrDefault(e=>e.Descriptor is {} d && ItemKey(d)==c.Key && e.ItemId==c.Target);
                    var dx=c.X??p.X;var dy=c.Y??p.Y;
                    if(c.Key is null || c.Target is not >0 || c.Index is not >0 || entry?.Descriptor is not {} item
                        || (c.X is null)!=(c.Y is null) || dx<0 || dy<0 || dx>=map.Width || dy>=map.Height
                        || !world.RequestDrop(item,c.Index.Value,dx,dy))
                    {Finish(world,map,"rejected",world.DropStatus??"Select an owned item identity and explicit drop quantity.");break;}
                    sent=true;
                }
                else if(!world.DropPending)Finish(world,map,world.ConfirmedDrop is {} drop && !ReferenceEquals(drop,startDrop)
                    && drop.Item.ItemId==c.Target && drop.Amount==c.Index && !world.InventoryUnsupported?"confirmed":"unconfirmed",world.DropStatus);
                break;
            case "discard":
                if(!sent)
                {
                    var entry=world.Inventory?.Entries.FirstOrDefault(e=>e.Descriptor is {} d && ItemKey(d)==c.Key && e.ItemId==c.Target);
                    if(c.Key is null || c.Target is not >1 || c.Index is not >0 || entry?.Descriptor is not {} item
                        || !world.RequestDiscard(item,c.Index.Value))
                    {Finish(world,map,"rejected","Select an owned item identity and explicit discard quantity.");break;}
                    sent=true;
                }
                else if(!world.DiscardPending)Finish(world,map,world.ConfirmedDiscard is {} receipt && receipt.Item.ItemId==c.Target
                    && receipt.Amount==c.Index?"confirmed":"unconfirmed",world.DiscardStatus);
                break;
            case "sell":
                if(!sent)
                {
                    var entry=world.Inventory?.Entries.FirstOrDefault(e=>e.Descriptor is {} d && ItemKey(d)==c.Key && e.ItemId==c.Target);
                    if(c.Key is null || c.Target is null || c.Index is not >0 || entry?.Descriptor is not {} item
                        || entry.Amount<c.Index || world.Shop?.SellOffer(c.Target.Value,world.GeneralSellPrice) is null
                        || !world.RequestShopTrade(false,item,c.Index.Value))
                    {Finish(world,map,"rejected","Select an owned stack, amount, and current merchant offer.");break;}
                    sent=true;
                }
                else if(!world.ShopPending)Finish(world,map,world.ShopStatus=="Sale complete."?"confirmed":"unconfirmed",world.ShopStatus);
                break;
            case "bank-open":
                if(!sent){sent=c.Target is {} banker && world.RequestBank(banker);if(!sent)Finish(world,map,"rejected","Known living banker required.");}
                else if(!world.BankPending)Finish(world,map,world.Bank is null?"unconfirmed":"received",world.BankStatus);
                break;
            case "bank-withdraw":
                if(!sent)
                {
                    sent=c.Key==BankKey(world) && c.Index is >0 && world.RequestBankTransfer(true,c.Index.Value);
                    if(!sent)Finish(world,map,"rejected","Fresh bank listing and affordable explicit amount required.");
                }
                else if(!world.BankPending)Finish(world,map,world.BankStatus=="Withdrawal confirmed."?"confirmed":"unconfirmed",world.BankStatus);
                break;
            case "locker-open": case "locker-view":
                if(!sent)
                {
                    sent=c.Op=="locker-view"?world.RequestLockerView():
                        c.X is {} lx && c.Y is {} ly && map.TileTypes.GetValueOrDefault((lx,ly))==69
                        && world.RequestLockerOpen(lx,ly);
                    if(!sent)Finish(world,map,"rejected","Select an adjacent bank locker tile on the current map.");
                }
                else if(world.LockerWireRevision>startLockerWireRevision)Finish(world,map,"received","Locker response received; inspect lockerWire.");
                break;
            case "locker-deposit":
                if(!sent)
                {
                    var item=world.Inventory?.Entries.FirstOrDefault(e=>e.Descriptor is {} d && ItemKey(d)==c.Key && e.ItemId==c.Target)?.Descriptor;
                    sent=c.Key is not null && c.Target is not null && c.Index is >0 && item is not null
                        && world.RequestLockerDeposit(item,c.Index.Value);
                    if(!sent)Finish(world,map,"rejected","Open an adjacent physical locker and select an owned stack and amount.");
                }
                else if(!world.LockerTransactionPending && world.LockerStatus=="Deposit complete.")Finish(world,map,"confirmed","Locker and inventory reconciled.");
                else if(world.LockerIssue is not null)Finish(world,map,"unconfirmed",world.LockerIssue);
                break;
            case "locker-withdraw":
                if(!sent)
                {
                    var item=world.Locker?.Entries.FirstOrDefault(e=>ItemKey(e.Descriptor)==c.Key && e.Descriptor.ItemId==c.Target)?.Descriptor;
                    sent=c.Key is not null && c.Target is not null && c.Index is >0 && item is not null
                        && world.RequestLockerWithdraw(item,c.Index.Value);
                    if(!sent)Finish(world,map,"rejected","Open an adjacent physical locker and select a stored stack and amount.");
                }
                else if(!world.LockerTransactionPending && world.LockerStatus=="Withdrawal complete.")Finish(world,map,"confirmed","Locker and inventory reconciled.");
                else if(world.LockerIssue is not null)Finish(world,map,"unconfirmed",world.LockerIssue);
                break;
            default: Finish(world,map,"rejected","Unknown action.");break;
        }
    }

    private void Reply(PlaytestCommand c,string status,string? detail=null,object? changes=null,string? reasonCode=null)
        =>output(JsonSerializer.Serialize(new {id=c.Id,status,reasonCode,detail,changes}));
    private bool CanHandOffLoot(WorldActor player,int? reserve,int fightHit,long now)
        => reserve is {} floor && player.Hp>0
            && player.Hp>=RetreatThreatRules.ActiveHealthFloor(floor,fightHit,lastHit,now-lastDamage);

    private void Finish(RechargedWorldState world,WorldMap map,string status,string? detail=null,int? opportunity=null,object? movement=null,string? reasonCode=null)
    {
        var c=activity.Command!;
        if(c.Op=="sit" && status=="confirmed" && c.X is {} seatX && c.Y is {} seatY
            && world.Player is {Sitting:true,ChairSitting:true} seated && (seated.X,seated.Y)==(seatX,seatY)
            && PlaytestSeatWait.IsTravelSeat(map,seatX,seatY))
            seatWait.Confirm(world.CurrentMapId,world.SceneRevision,seatX,seatY,
                c.CombatReserveHp??(int)Math.Ceiling(seated.MaxHp*.5),Environment.TickCount64);
        if(c.GroundCollection && c.Op=="walk" && status=="arrived" && c.Target is not null)
        {
            world.CancelMovementIntent();activity.Advance(c with {Op="pickup"});sent=false;
            started=Environment.TickCount64;deadline=started+20000;return;
        }
        if(c.Op=="gather")
            output(JsonSerializer.Serialize(new {status="mining-gather-summary",node=c.Target,outcome=status,reasonCode,
                strikes=world.AttackPacketsSent-gatherAttackBaseline,seconds=(Environment.TickCount64-started)/1000.0,
                confirmedOre=status=="confirmed"?1:0,remaining=c.Target is {} resource?world.ResourceAmount(resource):null,
                depleted=c.Target is {} depletedId && world.ResourceDepleted(depletedId),
                interrupted=status!="confirmed" && reasonCode is "health-low" or "mining-node-guarded" or "player-dead",
                x=world.Player?.X,y=world.Player?.Y}));
        if(activity.Mining.Sequence && c.Op=="walk")
            output(JsonSerializer.Serialize(new {status="mining-route-summary",node=c.Target,outcome=status,x=world.Player?.X,y=world.Player?.Y,targetX=c.X,targetY=c.Y,steps,reversals=activity.Movement.Reversals,
                directSteps=Math.Abs(activity.Movement.OriginX-c.X!.Value)+Math.Abs(activity.Movement.OriginY-c.Y!.Value),seconds=(Environment.TickCount64-started)/1000.0}));
        if(activity.Mining.Sequence && ((c.Op=="walk" && status=="arrived") || (c.Op=="face" && status=="sent")))
        {
            activity.Advance(c with {Op=c.Op=="walk"?"face":"gather"});
            sent=false;started=Environment.TickCount64;deadline=started+35000;
            if(c.Op=="face")
            {
                gatherAttackBaseline=world.AttackPacketsSent;
                output(JsonSerializer.Serialize(new {status="mining-phase",phase="mining",commandId=c.Id,hp=world.Player?.Hp}));
            }
            activity.Movement.ExpectedX=activity.Movement.ExpectedY=null;world.CancelMovementIntent();return;
        }
        var localReplan=activity.Mining.Sequence && reasonCode=="mining-node-guarded" && c.GatherReserveHp is {} miningReserve
            && world.Player is {} replanning && PlaytestMiningThreats.CanReplan(replanning.Hp,replanning.MaxHp,miningReserve,largestHit,
                Environment.TickCount64-lastDamage>=3000);
        var lureHandoff=(c.MiningLure && status=="arrived" || c.HandCollection && status is "arrived" or "sent") && world.Player is {} bait
            && PlaytestMiningLure.CanHandoff(bait.Hp,bait.MaxHp,c.CombatReserveHp,lastHit,Environment.TickCount64-lastDamage);
        var bedHandoff=c.Op=="walk" && c.TravelOnly && status=="arrived" && c.Section=="bed-approach"
            && world.Player is {} visitor && c.CombatReserveHp is {} bedReserve
            && CanHandOffLoot(visitor,bedReserve,0,Environment.TickCount64)
            && new[]{(1,0),(-1,0),(0,1),(0,-1)}.Any(offset=>
                PlaytestSeatWait.IsTravelSeat(map,visitor.X+offset.Item1,visitor.Y+offset.Item2));
        if(localReplan || lureHandoff || bedHandoff)
        {
            handoffDamage=lastDamage;huntHandoffUntil=Environment.TickCount64+(lureHandoff?PlaytestMiningLure.FollowHandoffMilliseconds:1500);idleNotBefore=huntHandoffUntil;
            if(localReplan)output(JsonSerializer.Serialize(new {status="mining-local-replan",node=c.Target,hp=world.Player?.Hp}));
        }
        var mined=activity.Mining.Sequence && c.Op=="gather" && status=="confirmed" && c.GatherReserveHp is not null;
        // A completed, nonlethal attack batch yields to the farmer for a health check.
        var heldBatch=c.Op=="fight" && status=="approached" && world.Player is {} fighter
            && HuntProgressWatch.BatchReady(activity.Combat.Attacks,c.AttackBatchSize,c.HealAtMissingHp,fighter.MaxHp-fighter.Hp) && world.Npcs.Any(n=>n.Id==c.Target && n.DiedMilliseconds is null);
        activity.Complete();
        var remaining=mined && c.Target is {} minedId && world.ResourceDepleted(minedId)?0:(int?)null;
        var handCollected=c.HandCollection && c.Op=="collect" && status=="confirmed";
        var departing=(mined || handCollected) && world.Player is {} miner && PlaytestMiningRecovery.DepartAfterHarvest(handCollected?0:remaining,
            PlaytestMiningThreats.AttackSteps(map,world.Doors,miner.X,miner.Y,RetreatThreats(world).Select(n=>(n.X,n.Y)).ToArray()));
        if((mined || c.HandCollection && c.Op=="collect" && status=="confirmed") && !departing)
        {
            // Hand a confirmed harvest to its caller without an idle/proximity
            // escape between consecutive budgeted harvests. New damage still wins.
            handoffDamage=lastDamage;huntHandoffUntil=Environment.TickCount64+1000;
            idleNotBefore=huntHandoffUntil;
        }
        var disengagingFight=c.Op=="fight" && activity.Combat.Attacks>0
            && status is "blocked" or "unconfirmed" or "stopped" or "target-stalled"
            && world.Npcs.Any(n=>n.Id==c.Target && n.DiedMilliseconds is null);
        if(disengagingFight && c.Target is {} disengaged)activity.Recovery.Target=(world.CurrentMapId,disengaged);
        var lootNow=Environment.TickCount64;
        var continueHold=c.Op=="fight" && c.HoldPosition && c.HuntContinuation && (status=="confirmed" || heldBatch)
            && world.Player is {} holder && holder.Hp>HealthFloor(c,holder)
            && world.NpcCombatIssue is null && PlaytestRestSite.HasSingleApproach(map,world.Doors,holder.X,holder.Y);
        if(continueHold && status=="confirmed" && activity.Combat.OwnKillingBlow && c.Target is {} defeated
            && activity.Combat.Definition is {} definition)
            ConfirmHeldAttacker(world,map,defeated,definition,lootNow);
        var arrivedAtHold=c.Op=="walk" && c.DefensivePosition && status=="arrived" && world.Player is {} defender
            && (defender.X,defender.Y)==(c.X,c.Y) && defender.Hp>HealthFloor(c,defender)
            && PlaytestRestSite.HasSingleApproach(map,world.Doors,defender.X,defender.Y);
        if((continueHold || arrivedAtHold) && world.Player is {} heldPlayer)
            heldFightHandoff=(world.CurrentMapId,world.SceneRevision,heldPlayer.X,heldPlayer.Y,
                HealthFloor(c,heldPlayer),lootNow+1500);
        var immediateLoot=c.Op=="fight" && c.HuntContinuation && status=="confirmed"
            && world.Player is {} looter
            && CanHandOffLoot(looter,c.CombatReserveHp ?? (int)(looter.MaxHp*.70),
                activity.Combat.LargestHit,lootNow);
        if(immediateLoot)
        {
            // Keep the handoff until looting ends or the combat reserve is reached.
            activity.Loot.Begin(c.CombatReserveHp ?? (int)(world.Player!.MaxHp*.70));
        }
        var recoverableHunt=c.Op=="fight" && c.HuntContinuation
            && status is "confirmed" or "approached" or "primary-ready" or "target-unavailable" or "target-unreachable" or "fight-not-ready" or "opportunity" or "target-stalled"
            && !InMeleeRange(world,map) && world.NpcCombatIssue is null;
        if(recoverableHunt)
        {
            // A bounded hunt result hands known damage to the farmer. A vanished
            // target is not new danger. A subsequent hit still triggers retreat.
            handoffDamage=lastDamage;
            huntHandoffUntil=Environment.TickCount64+3000;
        }
        if(c.Op is "walk" or "fight")world.CancelMovementIntent();
        if(c.Op=="walk")
        {
            if(status=="arrived")idleNotBefore=PlaytestMiningLure.ArrivalIdleDeadline(Environment.TickCount64,idleNotBefore);
        }
        if(c.Op is ("talk" or "reply" or "quest-select") && status is ("received" or "sent"))
            idleNotBefore=Math.Max(idleNotBefore,Environment.TickCount64+3000);
        var changes=Changes(world,map);
        if(movement is not null)changes["movement"]=movement;
        if(c.Op=="fight")changes["combat"]=FightDiagnostic(world,c.Target);
        if(opportunity is {} id && world.Npcs.FirstOrDefault(n=>n.Id==id) is {} other)
            changes["opportunityTarget"]=new {other.Id,other.DefinitionId,name=npcs.Name(other.DefinitionId)};
        Reply(c,status,detail,changes,reasonCode);
        if(c.Op=="fight" && c.HuntContinuation && status=="confirmed" && !manualControl && Threatened(world) && !immediateLoot && !continueHold)
        {
            BeginEscape(world,"Action could not continue near danger.");
            return;
        }
        if(departing && !manualControl)
        {
            BeginEscape(world,"Exhausted mining node beside a closing guardian.");
            return;
        }
        // A rejected scout step can leave the player safely behind a wall.
        // Use the same terrain and pursuit evidence as the recovery handoff.
        var safeScoutReplan = c.Op=="walk" && c.DirectStep && status=="blocked" && reasonCode=="route-unreachable"
            && emergencyMeleeMap==world.CurrentMapId && emergencyMeleeDefinitions.Count>0
            && c.MinFightHp is {} floor && world.Player is {} scout && scout.Hp>floor
            && Environment.TickCount64-lastDamage>3000 && SeparatedFromHuntThreats(world,map,Environment.TickCount64);
        if(!safeScoutReplan && !manualControl && !world.TransitionPending && world.Player is {Hp:>0} && status is "blocked" or "unconfirmed" or "stopped" or "target-unreachable" or "target-unavailable" or "fight-not-ready" or "target-stalled"
            && !(c.Op is ("walk" or "pickup") && world.Player is {} lootPlayer
                && CanHandOffLoot(lootPlayer,activity.Loot.Reserve,0,Environment.TickCount64))
            && !localReplan && (disengagingFight || !recoverableHunt && (Threatened(world) || Environment.TickCount64-lastDamage<3000)))
        {
            if(c.Op=="fight" && c.Target is {} target)activity.Recovery.Target=(world.CurrentMapId,target);
            var travelRecovery=reasonCode=="route-health-reserve" && (c.MinFightHp is null || c.TravelOnly) && !miningTelemetry && !c.MiningLure && !c.HandCollection && !c.GroundCollection;
            BeginEscape(world,"Action could not continue near danger.",requireRest:travelRecovery);
            activity.Recovery.UseTravelDash=travelRecovery && c.UseDash;
        }
    }
    private bool MiningNodeGuarded(RechargedWorldState world,WorldMap map,int x,int y)
    {
        var guards=world.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).Select(n=>(n.X,n.Y)).ToArray();
        return PlaytestMiningThreats.AttackSteps(map,world.Doors,x,y,guards) is {} steps && steps<PlaytestMiningThreats.MinimumStartSteps;
    }
    private bool RestSiteSafe(RechargedWorldState world,WorldMap map,long now,bool allowLocal=true)
        =>world.Entered && !world.TransitionPending && !world.MovePending && world.Player is {Hp:>0} p
            && now-lastDamage>=3000 && (RestTerrainSafe(world,map,p.X,p.Y,allowLocal)
                || StableSpikeRoomTile(world,map,p,now));

    private bool StableSpikeRoomTile(RechargedWorldState world,WorldMap map,WorldActor p,long now)
        =>spikeRoomRecovery.CanHold && now-lastDamage>=10000 && !world.MovePending
            && !world.TransitionPending && PlaytestMapHazards.IsSpike(map,p.X,p.Y) && !Threatened(world);

    private bool RestTerrainSafe(RechargedWorldState world,WorldMap map,int x,int y,bool allowLocal)
    {
        if(world.Player is not {Hp:>0} p || !PlaytestRestSite.IsTerrain(map,x,y)
            || damageArea.Contains(world.CurrentMapId,world.SceneRevision,x,y,Environment.TickCount64))return false;
        var threats=RetreatThreats(world).ToArray();
        var nearby=threats.Count(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=12);
        if(nearby==0)return true;
        // Nearby map coordinates can belong to another sealed room. Use the
        // shortest terrain-legal attack route before treating them as local
        // danger. Search exhaustion establishes sufficient separation here,
        // not that a creature can never reach this tile.
        var close=threats.Where(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=12)
            .Select(n=>(n.X,n.Y)).ToArray();
        if(!miningTelemetry && PlaytestRestSite.ThreatsSeparated(map,world.Doors,x,y,close))return true;
        if(!miningTelemetry || !allowLocal)return false;
        var learned=miningRestMemory.Prefers(world.CurrentMapId,map.Width,map.Height,x,y,threats.Select(n=>n.DefinitionId).Distinct().ToArray());
        var separation=threats.Min(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y));
        if(learned && separation>IdleDangerRadius)
        {
            bool Exit(int fx,int fy,int tx,int ty)=>!world.IsOccupied(tx,ty) && !IsHuntPortal(map,tx,ty)
                && CanTravelStep(world,map,fx,fy,tx,ty,planDoorOpening:true)
                && threats.All(n=>Math.Abs(n.X-tx)+Math.Abs(n.Y-ty)>1);
            if(PlaytestMiningRestSafety.CanRestOnLearnedTile(p.Hp,separation,IdleDangerRadius,true,
                PlaytestMiningEscape.HasRoom(map.Width,map.Height,x,y,nearby>=2?3:2,Exit)))return true;
        }
        var reserve=(int)Math.Ceiling(p.MaxHp*.25);
        if((long)p.Hp-reserve<(long)Math.Max(2,nearby)*Math.Max(largestHit,reserve))return false;
        var steps=PlaytestMiningThreats.AttackSteps(map,world.Doors,x,y,threats.Select(n=>(n.X,n.Y)).ToArray());
        return PlaytestMiningRestSafety.CanRestLocally(p.Hp,p.MaxHp,largestHit,nearby,steps,true);
    }

    private static string? TrainingKey(RechargedWorldState w)=>w.Attributes is null || w.Points is null ? null
        :Key(new {w.CurrentMapId,w.SceneRevision,w.Attributes,w.Points});
    private static string? BankKey(RechargedWorldState w)=>w.Bank is {} b && !w.BankPending && w.BankVisible && !w.InventoryUnsupported
        ?Key(new {w.CurrentMapId,w.SceneRevision,b.Context,b.Balance,cash=w.BankCash}):null;
    public (int X,int Y)? MovementDestination => activity.Recovery.Active
        ? activity.Recovery.Destination
        : activity.Command is {Op:"walk",X:{} x,Y:{} y} ? (x,y) : null;


}

using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    private IEnumerable<WorldNpc> RetreatThreats(RechargedWorldState world)
    {
        if(world.Player is not {} player)return [];
        var target=activity.Recovery.Target is {} t && t.Map==world.CurrentMapId?(int?)t.Id:null;
        var now=Environment.TickCount64;
        return world.Npcs.Where(n=>RetreatThreatRules.IsThreat(n,player.Id,now,npcs.Type(n.DefinitionId)==2,target));
    }
    private bool Threatened(RechargedWorldState world)=>world.Player is {} p && RetreatThreats(world).Any(n=>
        Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)<=12);

    private bool QuietHoldRest(RechargedWorldState world,WorldMap map,WorldActor p,long now)
        =>!manualControl && !stopWhenSafe && !miningTelemetry && !activity.Recovery.Active
            && emergencyMeleeMap==world.CurrentMapId && emergencyMeleeDefinitions.Count>0
            && p.Hp>emergencyMeleeReserve+largestHit && world.NpcCombatIssue is null
            && now-lastDamage>=3000 && !damageArea.Contains(world.CurrentMapId,world.SceneRevision,p.X,p.Y,now)
            && PlaytestRestSite.QuietHold(map,world.Doors,p.X,p.Y,RetreatThreats(world),
                n=>emergencyMeleeDefinitions.Contains(n.DefinitionId) && !FollowingPlayer(world,n,now)
                    && !(n.AttackTargetKind==1 && n.AttackTargetId==p.Id));

    private bool SeparatedFromHuntThreats(RechargedWorldState world,WorldMap map,long now)
    {
        if(!Threatened(world))return true;
        if(manualControl || miningTelemetry || emergencyMeleeMap!=world.CurrentMapId || emergencyMeleeDefinitions.Count==0
            || world.Player is not {} p || now-lastDamage<3000 || !RestSiteSafe(world,map,now))return false;
        return RetreatThreats(world).Where(n=>Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)<=12)
            .All(n=>emergencyMeleeDefinitions.Contains(n.DefinitionId) && !FollowingPlayer(world,n,now)
                && !(n.AttackTargetKind==1 && n.AttackTargetId==p.Id));
    }

    private bool InMeleeRange(RechargedWorldState world,WorldMap? map)=>world.Player is {} p
        && RetreatThreats(world).Any(n=>Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)<=IdleDangerRadius)
        && (map is null || emergencyMeleeMap!=world.CurrentMapId || !SeparatedFromHuntThreats(world,map,Environment.TickCount64));

    private void ReconcileRefusedPosture(RechargedWorldState world,int attemptedX,int attemptedY)
    {
        if(!miningTelemetry || world.Player is not {} p || world.MovePending)return;
        if(postureRecovery.Refused(world.CurrentMapId,p.X,p.Y,attemptedX,attemptedY)
            && world.RequestSit(false,reconcile:true))
        {
            postureRecovery.Requested();
            output(JsonSerializer.Serialize(new {status="mining-posture-reconcile",map=world.CurrentMapId,x=p.X,y=p.Y}));
        }
    }

    private void RetreatDiagnostic(RechargedWorldState world,string status,string? cause=null,int? direction=null,long? actionId=null)
    {
        var p=world.Player;
        output(JsonSerializer.Serialize(new {status,cause,actionId,mapId=world.CurrentMapId,x=p?.X,y=p?.Y,hp=p?.Hp,maxHp=p?.MaxHp,
            direction,movePending=world.MovePending,posturePending=world.PosturePending,
            retreatPlanCount=activity.Recovery.PlanCount,retreatNoRouteCount=activity.Recovery.NoRouteCount,
            retreatPlanMilliseconds=activity.Recovery.PlanMilliseconds,
            movement=activity.Recovery.Step is {} step?new {originX=step.X,originY=step.Y,nextX=step.NextX,nextY=step.NextY,pendingMs=Environment.TickCount64-step.Sent}:null,
            lastDamageMs=Environment.TickCount64-lastDamage,largestHit,
            threats=RetreatThreats(world).Select(n=>new {n.Id,n.DefinitionId,n.X,n.Y,targetId=n.AttackTargetId,
                targetKind=n.AttackTargetKind,attackAgeMs=n.AttackObservedMilliseconds is {} hit?(long?)(Environment.TickCount64-hit):null})}));
    }
    private void BeginEscape(RechargedWorldState world,string reason,bool requireRest=false,bool awaitResources=false)
    {
        var interruptedAction=activity.Command?.Id;
        if(activity.Command is {} pending)
        {
            if(pending.Op=="fight" && pending.Target is {} target)activity.Recovery.Target=(world.CurrentMapId,target);
            Reply(pending,"cancelled","Emergency retreat superseded input.");
        }
        activity.BeginRecovery(requireRest,awaitResources);
        world.CancelMovementIntent();world.Harvest.Cancel();
        while(commands.Reader.TryRead(out var queued))Reply(queued,"cancelled","Emergency retreat superseded queued input.");
        var cause=reason switch {"Idle near incoming danger."=>"idle-danger", "Action could not continue near danger."=>"action-danger", "Requested safe recovery."=>"rest-recovery", "Requested mining work escape."=>"work-escape", "Exhausted mining node beside a closing guardian."=>"harvest-departure", _=>"safe-stop"};
        RetreatDiagnostic(world,"retreating",cause,actionId:interruptedAction);
    }
    private readonly EscapeRefusals escapeRefusals=new();

    private bool CanRefreshRecovery(RechargedWorldState world)
        =>!stopWhenSafe && !manualControl && !miningTelemetry && !world.HumanVerificationRequired
            && !world.MovePending && !world.MovementRecoveryPending && !world.DashPending
            && !world.PosturePending && !world.EquipmentPending && !world.ItemUsePending
            && !world.StatSpendPending && !world.Harvest.Pending && world.PendingPickup is null
            && !world.CutsceneInputLocked && world.NpcCombatIssue is null && marketRead is null
            && world.RecoveryRequirement==WorldRecoveryRequirement.None;

    private void ReplyHuntRecovery(PlaytestCommand command,RechargedWorldState world,WorldMap map,long now)
    {
        if(command.MapId!=world.CurrentMapId || !command.HuntContinuation
            || command.MinFightHp is not {} resume || command.CombatReserveHp is not {} reserve)
        {Reply(command,"rejected","Hunt recovery requires the observed map and explicit health limits.");return;}
        var p=world.Player;
        var settled=world.Entered && !world.TransitionPending && !world.MovePending && !world.MovementRecoveryPending
            && !world.DashPending && !world.PosturePending && !world.EquipmentPending && !world.ItemUsePending
            && !world.StatSpendPending && !world.Harvest.Pending && world.PendingPickup is null
            && !world.CutsceneInputLocked && !world.InventoryUnsupported && world.NpcCombatIssue is null
            && world.RecoveryRequirement==WorldRecoveryRequirement.None && p is {Sitting:false};
        var positions=RetreatThreats(world).Select(n=>(n.X,n.Y)).ToArray();
        var attackSteps=p is null?0:PlaytestMiningThreats.AttackSteps(map,world.Doors,p.X,p.Y,positions)??33;
        bool Step(int fx,int fy,int x,int y)=>!world.IsOccupied(x,y) && !IsHuntPortal(map,x,y)
            && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:false)
            && positions.All(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)>1);
        var nearby=p is null?0:positions.Count(n=>Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)<=8);
        var room=p is not null && PlaytestRestSite.IsTerrain(map,p.X,p.Y)
            && PlaytestMiningEscape.HasRoom(map.Width,map.Height,p.X,p.Y,nearby>=2?3:2,Step);
        if(p is null || !PlaytestMovementRecovery.CanResumeHunt(settled,stopWhenSafe || manualControl || activity.Recovery.RequireRest,
            p.Hp,p.MaxHp,resume,reserve,largestHit,now-lastDamage,attackSteps,room))
        {Reply(command,"recovering","Hunt recovery still needs health, quiet separation, settled state and room.");return;}
        activity.Recovery.End();world.CancelMovementIntent();
        handoffDamage=lastDamage;huntHandoffUntil=now+1500;idleNotBefore=huntHandoffUntil;
        RetreatDiagnostic(world,"safe","hunt-handoff");
        Reply(command,"confirmed","Hunt recovery handed back to fresh target selection.");
    }

    private void ReplyExitRecovery(PlaytestCommand command,RechargedWorldState world,WorldMap map)
    {
        if(stopWhenSafe || manualControl || command.MapId!=world.CurrentMapId
            || command.Target is not {} target || target==world.CurrentMapId
            || !map.Portals.Any(p=>p.DestinationMapId==target && PlaytestRecoveryExit.IsExit(p)))
        {Reply(command,"rejected","Room recovery requires an observed adjacent ordinary exit.");return;}
        Reply(command,"recovering","Leaving the hunting room before resting.");
        if(!activity.Recovery.Active)BeginEscape(world,"Requested safe recovery.",requireRest:true);
        activity.Recovery.RequireRest=true;
        activity.Recovery.Exit=(world.CurrentMapId,target);
    }

    private void ReplyRecovery(PlaytestCommand command,RechargedWorldState world,WorldMap map,long now)
    {
        if(manualControl)
        {Reply(command,"rejected","Automatic recovery is unavailable in manual-control mode.",reasonCode:"manual-recovery-disabled");return;}
        if(command.RecoveryIntent=="exit"){ReplyExitRecovery(command,world,map);return;}
        if(command.RecoveryIntent=="hunt"){ReplyHuntRecovery(command,world,map,now);return;}
        if(command.RecoveryIntent is not (null or "heal" or "work" or "resources" or "policy"))
        {Reply(command,"rejected","Unknown recovery intent.");return;}
        if(command.MapId!=world.CurrentMapId || world.Player is not {Hp:>0} player || !world.Entered || world.TransitionPending)
        {Reply(command,"rejected","Recovery requires a living player on the observed map.");return;}
        if(command.EmergencyMeleeDefinitions is not null && !ConfigureEmergencyMelee(world,command))
        {Reply(command,"rejected","Emergency recovery requires explicit allowed definitions and melee gear.");return;}
        if(command.RecoveryIntent=="policy")
        {
            if(command.EmergencyMeleeDefinitions is null){Reply(command,"rejected","Explicit emergency policy required.");return;}
            Reply(command,"confirmed","Emergency policy configured; no gameplay input sent.");return;
        }
        var resumeWork=command.RecoveryIntent is "work" or "resources";
        if(resumeWork && (command.MiningResumeHp is not {} resumeHp || resumeHp<Math.Ceiling(player.MaxHp*.25) || resumeHp>player.MaxHp))
        {Reply(command,"rejected","Work escape requires a valid mining resume threshold.");return;}
        if(resumeWork)miningResumeHp=command.MiningResumeHp;
        Reply(command,"recovering",resumeWork?"Escaping danger before replanning work.":"Moving to safe ordinary ground for recovery.");
        if(!activity.Recovery.Active)
            BeginEscape(world,resumeWork?"Requested mining work escape.":"Requested safe recovery.",requireRest:!resumeWork,awaitResources:command.RecoveryIntent=="resources");
        else
        {
            activity.Recovery.RequireRest=!resumeWork;
            activity.Recovery.AwaitResources=command.RecoveryIntent=="resources";
        }
        Escape(world,map,now);
    }

    private bool TryRecoveryCommand(RechargedWorldState world,WorldMap map,long now)
    {
        if(!commands.Reader.TryPeek(out var next))return false;
        // Escape can stand the player while the route driver's post-bed stand is queued.
        var alreadyStanding=next.Op=="stand" && next.MapId==world.CurrentMapId && world.Entered
            && !world.TransitionPending && !world.PosturePending && world.Player is {Hp:>0,Sitting:false};
        // Input may arrive just after BeginEscape drained the queue. A guarded
        // hunt step is tied to the old position; acknowledge cancellation so
        // the owner can immediately observe recovery and request a handoff.
        var staleHuntAction=next.Op is ("walk" or "fight") && !next.TravelOnly && next.MinFightHp is not null
            && next.EmergencyMeleeDefinitions is {Length:>0};
        if(next.Op!="recover" && !alreadyStanding && !staleHuntAction)return false;
        if(!commands.Reader.TryRead(out next))return false;
        if(next.Id<=lastId || next.Id<=0)Reply(next,"rejected","Use a new increasing command ID.");
        else
        {
            lastId=next.Id;
            if(staleHuntAction)Reply(next,"cancelled","Emergency retreat superseded queued hunt input.");
            else if(alreadyStanding)Reply(next,"confirmed","Already standing.");
            else ReplyRecovery(next,world,map,now);
        }
        return true;
    }

    private void RememberRefusedEscapeStep(int map,int scene,int x,int y,int nextX,int nextY,long now)
    {
        emergencyRoute.RefusedStep(x,y,nextX,nextY,now);
        escapeRefusals.Record(map,scene,x,y,now);
    }

    private void Escape(RechargedWorldState world,WorldMap map,long now)
    {
        if(!world.Entered || world.TransitionPending || world.Player is not {} p)return;
        if(p.Hp<=0)return; // Await the server's recovery scene; never invent revival.
        if(activity.Recovery.TravelDashInFlight)
        {
            if(world.DashOutcome==WorldActionOutcome.Uncertain)
                throw new SessionRecoveryException(SessionFailureCause.MovementConfirmationTimeout,
                    "Escape dash position was not confirmed; refresh before movement.");
            if(world.DashPending)return;
            activity.Recovery.TravelDashInFlight=false;
        }
        if(activity.Recovery.Step is {} requested && !world.MovePending && now-requested.Sent>=300)
        {
            if(requested.Map==world.CurrentMapId && PlaytestMovementRecovery.SettledAtOrigin(
                requested.X,requested.Y,requested.NextX,requested.NextY,p.X,p.Y,world.MovePending))
            {
                RememberRefusedEscapeStep(requested.Map,world.SceneRevision,requested.X,requested.Y,requested.NextX,requested.NextY,now);
                ReconcileRefusedPosture(world,requested.NextX,requested.NextY);
                RetreatDiagnostic(world,"retreat-progress","escape-step-refused");
            }
            activity.Recovery.Step=null;
        }
        if(activity.Recovery.Exit is {} exit)
        {
            if(world.CurrentMapId==exit.Destination)activity.Recovery.Exit=null;
            else if(world.CurrentMapId!=exit.Source)
                throw new InvalidOperationException("Room recovery arrived on an unexpected map; reconcile before moving.");
            else
            {
                if(world.MovePending || world.EquipmentPending || world.PosturePending || now<activity.Recovery.NextStep)return;
                if(p.Sitting){world.RequestSit(false);return;}
                var guards=RetreatThreats(world).Select(n=>(n.X,n.Y)).ToArray();
                var route=PlaytestRecoveryExit.Route(map,p.X,p.Y,exit.Destination,
                    (fx,fy,x,y)=>!world.IsWalkOccupied(x,y) && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:true),
                    (x,y)=>Math.Max(PlaytestMiningRecovery.EscapeExposure(x,y,guards),PlaytestMapHazards.Exposure(map,x,y)));
                if(route?.Path.Direction is {} exitDirection && world.RequestMove(exitDirection))
                {
                    activity.Recovery.Step=(world.CurrentMapId,p.X,p.Y,p.X+(exitDirection==1?-1:exitDirection==3?1:0),p.Y+(exitDirection==2?-1:exitDirection==0?1:0),now);
                    activity.Recovery.NextStep=now+300;
                    RetreatDiagnostic(world,"movement-requested","room-exit",exitDirection);return;
                }
                if(now>=activity.Recovery.NoticeAt)
                {activity.Recovery.NoticeAt=now+5000;RetreatDiagnostic(world,"retreat-blocked","room-exit-blocked");}
                // Keep the selected exit, but do not stand under attack while a
                // moving creature blocks it. Ordinary escape buys separation;
                // every settled step checks the doorway route again.
            }
        }
        var threats=RetreatThreats(world).ToArray();
        if(miningTelemetry && !world.MovePending && !world.PosturePending && !world.EquipmentPending)
        {
            var workThreats=threats.Select(n=>(n.X,n.Y)).ToArray();
            var attackSteps=workThreats.Length==0?33:PlaytestMiningThreats.AttackSteps(map,world.Doors,p.X,p.Y,workThreats);
            var resourceReady=!activity.Recovery.AwaitResources || map.Resources.Any(r=>miningResourceTypes.Contains(r.Type)
                && world.CanAttemptResource(r.Id));
            var workReady=resourceReady && PlaytestMiningRecovery.CanResumeWork(p.Hp,p.MaxHp,miningResumeHp,largestHit,attackSteps,
                now-lastDamage>=3000,activity.Recovery.RequireRest,stopWhenSafe) && PlaytestRestSite.IsTerrain(map,p.X,p.Y);
            if(workReady)
            {
                bool Step(int fx,int fy,int x,int y)=>!world.IsOccupied(x,y) && !IsHuntPortal(map,x,y) && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:true);
                var nearby=threats.Count(n=>Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)<=8);
                workReady=PlaytestMiningEscape.HasRoom(map.Width,map.Height,p.X,p.Y,nearby>=2?3:2,Step);
            }
            if(workReady)
            {
                activity.Recovery.End();world.CancelMovementIntent();
                handoffDamage=lastDamage;huntHandoffUntil=now+1500;idleNotBefore=huntHandoffUntil;
                RetreatDiagnostic(world,"safe","work-handoff");return;
            }
        }
        var wantsRest=activity.Recovery.RequireRest || miningTelemetry;
        var safe=activity.Recovery.Exit is null && (wantsRest?RestSiteSafe(world,map,now,allowLocal:!stopWhenSafe):SeparatedFromHuntThreats(world,map,now) && now-lastDamage>3000 && !world.MovePending
            && (!PlaytestMapHazards.IsSpike(map,p.X,p.Y) || StableSpikeRoomTile(world,map,p,now)));
        if(!safe)activity.Recovery.SafeSince=0;
        if(safe)
        {
            // Verify settled safety across snapshots before handing off to sit.
            if(activity.Recovery.SafeSince==0)activity.Recovery.SafeSince=now;
            if(stopWhenSafe && now-activity.Recovery.SafeSince<1000)return;
            world.CancelMovementIntent();
            if(world.MovePending)return;
            activity.Recovery.End();RetreatDiagnostic(world,"safe");return;
        }
        // Keep moving during recent damage, including an attacker outside the current snapshot.
        if(now>=activity.Recovery.DiagnosticAt){activity.Recovery.DiagnosticAt=now+(world.MovePending?1000:5000);RetreatDiagnostic(world,"retreat-progress");}
        if(world.MovePending || world.EquipmentPending || world.PosturePending || now<activity.Recovery.NextStep)return;
        if(p.Sitting){world.RequestSit(false);return;}
        var planStarted=System.Diagnostics.Stopwatch.GetTimestamp();
        int Exposure(int x,int y)=>threats.Sum(n=>Math.Max(0,13-Math.Abs(n.X-x)-Math.Abs(n.Y-y))*8);
        var restDirection=wantsRest && !Threatened(world) && !PlaytestRestSite.IsTerrain(map,p.X,p.Y)
            ?PlaytestRestSite.Departure(map,p.X,p.Y,
                (fx,fy,x,y)=>!world.IsOccupied(x,y) && !IsHuntPortal(map,x,y) && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:true),
                (x,y)=>threats.All(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)>12)):null;
        int? restRouteDirection=null;
        var closePass=!stopWhenSafe && PlaytestMiningRecovery.CanPassClose(p.Hp,p.MaxHp,largestHit);
        var positions=threats.Select(n=>(n.X,n.Y)).ToArray();
        var directEscape=PlaytestMiningRecovery.DirectEscape(map.Width,map.Height,p.X,p.Y,
            positions,(fx,fy,x,y)=>!world.IsOccupied(x,y) && !IsHuntPortal(map,x,y)
                && !huntNavigation.IsBlocked(fx,fy,x,y,now)
                && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:true),miningTelemetry && closePass);
        if(miningTelemetry && directEscape is null)
        {
            var definitions=threats.Select(n=>n.DefinitionId).Distinct().ToArray();
            bool RecoveryStep(int fx,int fy,int x,int y)=>!world.IsOccupied(x,y) && !IsHuntPortal(map,x,y)
                && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:true)
                && positions.All(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)>=(closePass?2:3));
            int TravelRisk(int x,int y)=>closePass?0:positions.Sum(n=>Math.Max(0,5-Math.Abs(n.X-x)-Math.Abs(n.Y-y))*4);
            var planned=PlaytestMiningRecovery.Route(map.Width,map.Height,p.X,p.Y,RecoveryStep,
                (x,y)=>RestTerrainSafe(world,map,x,y,allowLocal:!stopWhenSafe)
                    && (positions.All(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)>14)
                        || !stopWhenSafe && miningRestMemory.Prefers(world.CurrentMapId,map.Width,map.Height,x,y,definitions)),
                (x,y)=>miningRestMemory.Prefers(world.CurrentMapId,map.Width,map.Height,x,y,definitions),activity.Recovery.RestTarget,
                (x,y)=>RestTerrainSafe(world,map,x,y,allowLocal:!stopWhenSafe),
                (x,y)=>miningRestMemory.Preference(world.CurrentMapId,map.Width,map.Height,x,y,definitions),TravelRisk,preferredDetour:closePass?2:12);
            if(planned is not null && (activity.Recovery.RestTarget is null || (planned.X,planned.Y)!=(activity.Recovery.RestTarget.X,activity.Recovery.RestTarget.Y)))
                output(JsonSerializer.Serialize(new {status="mining-rest-choice",map=world.CurrentMapId,x=p.X,y=p.Y,
                    targetX=planned.X,targetY=planned.Y,direction=planned.Direction,steps=planned.Steps,source="live-safe-route"}));
            activity.Recovery.RestTarget=planned;
            restRouteDirection=planned?.Direction;
        }
        else if(!miningTelemetry && !stopWhenSafe && !manualControl
            && activity.Recovery.Exit is null && emergencyMeleeMap==world.CurrentMapId
            && threats.Length>0 && threats.All(n=>emergencyMeleeDefinitions.Contains(n.DefinitionId))
            && now-lastDamage>=3000 && p.Hp>p.MaxHp*.5
            && (directEscape is null || PlaytestRestSite.CanContinueHuntRest(p.X,p.Y,positions,activity.Recovery.RestTarget)))
        {
            // With a moving pack, replanning only for this step can circle the room.
            // Keep a reachable rest tile while it remains clear; recheck every edge.
            bool Step(int fx,int fy,int x,int y)=>PlaytestRestSite.HasRouteClearance(x,y,positions) && !world.IsOccupied(x,y)
                && !IsHuntPortal(map,x,y) && !PlaytestMapHazards.IsSpike(map,x,y)
                && !emergencyRoute.Navigation.IsBlocked(fx,fy,x,y,now)
                && CanTravelStep(world,map,fx,fy,x,y);
            var planned=PlaytestRestSite.PlanHuntRest(map,world.Doors,p.X,p.Y,positions,Step,
                (x,y)=>damageArea.Contains(world.CurrentMapId,world.SceneRevision,x,y,now),
                Exposure,activity.Recovery.RestTarget);
            // Only a freshly validated route can supersede the short escape.
            if(planned is not null)directEscape=null;
            if(planned is not null && (planned.X,planned.Y)!=(activity.Recovery.RestTarget?.X,activity.Recovery.RestTarget?.Y))
                output(JsonSerializer.Serialize(new {status="hunt-rest-choice",map=world.CurrentMapId,x=p.X,y=p.Y,
                    targetX=planned.X,targetY=planned.Y,steps=planned.Steps}));
            activity.Recovery.RestTarget=planned;
            restRouteDirection=planned?.Direction;
        }
        var direction=directEscape ?? restRouteDirection ?? restDirection ??
            PlaytestMiningRecovery.EmergencyDirection(emergencyRoute,map,world.Doors,p.X,p.Y,
                (x,y)=>world.IsOccupied(x,y) || activity.Recovery.Exit is not null && map.PortalAt(x,y) is not null,
                positions);
        activity.Recovery.PlanCount++;
        if(direction is null)activity.Recovery.NoRouteCount++;
        activity.Recovery.PlanMilliseconds+=System.Diagnostics.Stopwatch.GetElapsedTime(planStarted).TotalMilliseconds;
        if(activity.Recovery.UseTravelDash && direction==p.Direction && threats.Length>0
            && world.CanUseSkill(6) && world.DashClearDistance(6)==2)
        {
            var dx=p.Direction==1?-1:p.Direction==3?1:0;
            var dy=p.Direction==2?-1:p.Direction==0?1:0;
            var ax=p.X+dx;var ay=p.Y+dy;var bx=ax+dx;var by=ay+dy;
            bool EscapeStep(int fx,int fy,int x,int y)=>!world.IsOccupied(x,y) && !IsHuntPortal(map,x,y)
                && CanTravelStep(world,map,fx,fy,x,y,planDoorOpening:false);
            if(EscapeStep(p.X,p.Y,ax,ay) && EscapeStep(ax,ay,bx,by)
                && Exposure(ax,ay)<Exposure(p.X,p.Y) && Exposure(bx,by)<Exposure(ax,ay)
                && threats.All(n=>Math.Abs(n.X-bx)+Math.Abs(n.Y-by)>=Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y))
                && world.RequestSkill(6))
            {
                activity.Recovery.TravelDashInFlight=true;
                activity.Recovery.Step=(world.CurrentMapId,p.X,p.Y,bx,by,now);
                activity.Recovery.Destination=(bx,by);
                activity.Recovery.NextStep=now+300;
                RetreatDiagnostic(world,"movement-requested","travel-escape-dash",p.Direction);
                return;
            }
        }
        var timedEscape=!stopWhenSafe && !manualControl && !miningTelemetry && emergencyMeleeMap==world.CurrentMapId;
        if(direction is {} d && (timedEscape?world.RequestMoveWithReadyTick(d):world.RequestMove(d)))
        {
            activity.Recovery.Destination=directEscape is null && activity.Recovery.RestTarget is {} goal?(goal.X,goal.Y)
                :(p.X+(d==1?-1:d==3?1:0),p.Y+(d==2?-1:d==0?1:0));
            activity.Recovery.Step=(world.CurrentMapId,p.X,p.Y,p.X+(d==1?-1:d==3?1:0),p.Y+(d==2?-1:d==0?1:0),now);
            RetreatDiagnostic(world,"movement-requested","escape-step",d);
            activity.Recovery.DiagnosticAt=now+1000;
            activity.Recovery.NextStep=now+RechargedWorldState.LocalStepMilliseconds;return;
        }
        if(direction is null && FightBlockedEscape(world,now))return;
        // A settled movement failure with no remaining escape route merits a
        // fresh session. The host releases this connection before the farmer retries.
        if(direction is null && CanRefreshRecovery(world)
            && escapeRefusals.NeedsRefresh(world.CurrentMapId,world.SceneRevision,p.X,p.Y,now,
                Threatened(world),activity.Recovery.RequireRest))
        {
            RetreatDiagnostic(world,"retreat-blocked","escape-movement-refresh");
            throw new SessionRecoveryException(SessionFailureCause.MovementConfirmationTimeout, "The server did not confirm movement. Reconnect before trying again.");
        }
        if(direction is null && now>=activity.Recovery.NoticeAt)
        {activity.Recovery.NoticeAt=now+5000;RetreatDiagnostic(world,"retreat-blocked", "no-legal-escape");}
    }

}

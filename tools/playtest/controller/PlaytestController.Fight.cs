using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{

    private string? FightStallCause(RechargedWorldState world, long now, int? targetId=null)
    {
        var target = world.Npcs.FirstOrDefault(n => n.Id == (targetId ?? activity.Command?.Target));
        if (world.Player is not {} player || target is null || activity.Combat.Definition is null) return null;
        var adjacent = Math.Abs(target.X-player.X)+Math.Abs(target.Y-player.Y) == 1;
        return activity.Combat.Watch.StallCause(now, activity.Combat.Attacks, adjacent);
    }

    private object FightDiagnostic(RechargedWorldState world,int? targetId)
    {
        var now=Environment.TickCount64;
        var target=world.Npcs.FirstOrDefault(n=>n.Id==targetId);
        return new {targetId,definitionId=activity.Combat.Definition ?? target?.DefinitionId,attacks=activity.Combat.Attacks,fightDamage=activity.Combat.Damage,fightLargestHit=activity.Combat.LargestHit,largestHit,
            elapsedMs=now-started,noHealthProgressMs=activity.Combat.Definition is null?0:now-activity.Combat.Watch.LastHealthProgress,noMovementProgressMs=activity.Combat.Definition is null?0:now-activity.Combat.Watch.LastMovementProgress,
            playerX=world.Player?.X,playerY=world.Player?.Y,hp=world.Player?.Hp,maxHp=world.Player?.MaxHp,
            targetX=target?.X,targetY=target?.Y,targetHpPercent=target?.HealthPercent,targetDead=target?.DiedMilliseconds is not null,ownKillingBlow=activity.Combat.OwnKillingBlow,
            experienceDelta=world.Experience is {} xp && startExperience is {} baseline?(long?)(xp.Total-baseline.Total):null,
            attackTargetIsPlayer=target?.AttackObservedMilliseconds is not null && world.Player is {} actor
                ?(bool?)(target.AttackTargetKind==1 && target.AttackTargetId==actor.Id):null,
            followingPlayer=target is not null && FollowingPlayer(world,target,now),
            attackAgeMs=target?.AttackObservedMilliseconds is {} observed?(long?)(now-observed):null,
            pendingMs=world.PendingMoveAgeMilliseconds,movementRecoveryPending=world.MovementRecoveryPending,
            nextX=world.PendingMoveDestination?.X,nextY=world.PendingMoveDestination?.Y,
            movePending=world.MovePending,posturePending=world.PosturePending,transitionPending=world.TransitionPending,
            lastDamageMs=now-lastDamage,
            cause=FightStallCause(world,now,targetId)};
    }

    private void RequestKiteStep(RechargedWorldState world,WorldActor player,int direction,long now)
    {
        if(!world.RequestMove(direction))return;
        activity.Movement.StepOriginX=player.X;
        activity.Movement.StepOriginY=player.Y;
        activity.Movement.ExpectedX=player.X+(direction==1?-1:direction==3?1:0);
        activity.Movement.ExpectedY=player.Y+(direction==2?-1:direction==0?1:0);
        activity.Movement.StepRequestedAt=now;
        nextStep=now+300;
    }

    private void Fight(RechargedWorldState world,WorldMap map,PlaytestCommand command,long now)
    {
        if(now>=activity.Combat.NextDiagnostic)
        {
            activity.Combat.NextDiagnostic=now+1000;
            output(System.Text.Json.JsonSerializer.Serialize(new {status="combat-progress",commandId=command.Id,
                changes=new {combat=FightDiagnostic(world,command.Target)}}));
        }
        var p=world.Player!;
        var target=world.Npcs.FirstOrDefault(n=>n.Id==command.Target);
        if(command.HoldPosition && (command.Kite || command.ApproachOnly || command.X is null || command.Y is null
            || (p.X,p.Y)!=(command.X.Value,command.Y.Value)))
        {Finish(world,map,"blocked","Stationary combat requires its explicit current tile and cannot kite or approach.",reasonCode:"fight-anchor-changed");return;}

        if(command.HoldPosition && command.HuntContinuation && activity.Combat.Attacks==0
            && target is not null && target.DiedMilliseconds is null
            && Math.Abs(target.X-p.X)+Math.Abs(target.Y-p.Y)>1)
        {
            // A same-species blocker can prevent the selected pursuer from
            // reaching this tile. Never wait under its attacks or switch away
            // after attacking the original creature.
            var blocker=world.Npcs.Where(n=>n.Id!=target.Id && n.DefinitionId==target.DefinitionId
                && Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)==1 && HuntCreature(world,n))
                .OrderBy(n=>n.Id).FirstOrDefault();
            if(blocker is not null)
            {
                command=command with {Target=blocker.Id};activity.RetargetHeldFight(command);
                target=blocker;activity.Combat.Watch.Reset(now,p.X,p.Y,target.HealthPercent);
                output(System.Text.Json.JsonSerializer.Serialize(new {status="combat-retarget",commandId=command.Id,
                    targetId=target.Id,definitionId=target.DefinitionId,reasonCode="corner-blocker"}));
            }
        }

        if(activity.Combat.PendingBowSample is {} sample)
        {
            var hit=target?.Hits.FirstOrDefault(h=>h.AttackerId==p.Id && h.StartedMilliseconds>sample.PreviousHit);
            if(hit is not null && now-sample.SentAt<=650)
            {
                output(System.Text.Json.JsonSerializer.Serialize(new {status="combat-progress",commandId=command.Id,
                    changes=new {bowShot=new {definitionId=target!.DefinitionId,shotDistance=sample.Distance,
                        shotDamage=hit.Damage,shotCritical=hit.Critical}}}));
                activity.Combat.PendingBowSample=null;
            }
            else if(now-sample.SentAt>=650)activity.Combat.PendingBowSample=null;
        }
        if(activity.Combat.Definition is null)
        {
            // These outcomes precede any attack/move from this fight. Callers may
            // reobserve and select anew; ambiguous outcomes after dispatch stay strict.
            if(world.Experience is null)
            {Finish(world,map,"rejected","Fight requires known EXP.",reasonCode:"experience-unavailable");return;}
            if(command.AttackBatchSize is {} batch && (batch is <1 or >40 || !command.HuntContinuation))
            {Finish(world,map,"rejected","Short attack batches require continuous hunting and a size of1–40.");return;}
            if(command.HealAtMissingHp is not null && (command.HealAtMissingHp <= 0 || command.AttackBatchSize is null || !command.HoldPosition))
            {Finish(world,map,"rejected","A healing checkpoint requires a positive HP deficit and a stationary attack batch.");return;}
            if(command.AttackRange is not null && command.AttackRange != PlaytestKiting.BowRange(p.Equipment.ElementAtOrDefault(3)))
            {Finish(world,map,"rejected","Attack range must match the observed supported bow.");return;}
            if(command.IsolatedFight && command.ThreatRadius is not >0)
            {Finish(world,map,"rejected","Isolated clearing requires an explicit threat radius.");return;}
            if(command.Kite && command.AttackRange is null)
            {Finish(world,map,"rejected","Kiting requires an explicit supported bow range.");return;}
            if(p.Hp<(command.MinFightHp ?? (int)Math.Ceiling(p.MaxHp*.90)) || p.Sitting)
            {Finish(world,map,"fight-not-ready",p.Sitting?"Player is sitting; stand before selecting again.":"Player needs health recovery before selecting again.");return;}
            var selectionRange=command.HoldPosition?48:12;
            string? unavailable=target is null?"Selected creature disappeared."
                :!PlaytestFightEligibility.CanTarget(npcs.Type(target.DefinitionId),npcs.ReferenceStats(target.DefinitionId),target,p.Id,now)?"Selected entity is not a creature or a recently observed hostile quest NPC."
                :target.DiedMilliseconds is not null?"Selected creature is already dead."
                :target.HealthPercent is <100 && !(command.HuntContinuation && CanResumeCreature(world,target))?"Selected creature is no longer fresh."
                :!command.ApproachOnly && Math.Abs(target.X-p.X)+Math.Abs(target.Y-p.Y)>selectionRange?"Selected creature moved outside fight range."
                :Contested(world,target,allowRetaliation:command.HuntContinuation)?"Selected creature is contested.":null;
            if(unavailable is not null)
            {
                if(target is null && command.ApproachOnly && command.Kite && command.HuntContinuation)
                    RememberInterruptedPrimaryApproach(command);
                Finish(world,map,"target-unavailable",unavailable);
                return;
            }
            activity.Combat.Definition=target!.DefinitionId;activity.Combat.Watch.Reset(now,p.X,p.Y,target.HealthPercent);
            activity.Combat.NextKiteAttack=now;
        }
        var combatUnsafe=world.NpcCombatIssue is not null || p.Hp<(command.CombatReserveHp is {} reserve?RetreatThreatRules.ActiveHealthFloor(reserve,activity.Combat.LargestHit,lastHit,now-lastDamage):Math.Max(p.MaxHp*.70,largestHit*2.0));
        if(target is not null && target.DefinitionId!=activity.Combat.Definition)
        {Finish(world,map,command.ApproachOnly?"target-unavailable":"blocked","Target identity changed.");return;}
        if(target is not null && Contested(world,target,allowRetaliation:command.HuntContinuation))
        {Finish(world,map,command.ApproachOnly?"target-unavailable":"blocked","Another player is fighting this target.",reasonCode:"target-contested");return;}
        activity.Combat.Watch.Observe(now,p.X,p.Y,target?.HealthPercent);
        activity.Combat.Death|=target?.DiedMilliseconds is not null && target.Hits.Any(h=>h.AttackerId==p.Id);
        // A server-marked lethal hit by this player is direct kill credit even
        // when no EXP is awarded. Mere disappearance/rounded zero/earlier hits
        // still cannot prove a kill without the existing EXP evidence.
        activity.Combat.OwnKillingBlow|=target?.DiedMilliseconds is not null
            && target.Hits.Any(h=>h.KillingBlow && h.AttackerId==p.Id);
        if(activity.Combat.OwnKillingBlow || activity.Combat.Death && world.Experience!.Total>startExperience!.Total)
        {
            // A completed hunt must not idle beside another attacker merely to
            // collect a quiet damage sample. Finish preserves the kill evidence
            // and hands danger directly to escape, including pending movement.
            var continuous=command.HuntContinuation;
            if(now-lastDamage<3000 && !continuous)
            {
                if(combatUnsafe)
                    Finish(world,map,"blocked","Health reserve reached while settling the benchmark.");
                return;
            }
            Finish(world,map,"confirmed",$"Fight: {activity.Combat.Attacks} attack requests, {(now-started)/1000.0:F1}s, +{world.Experience!.Total-startExperience!.Total} EXP, HP {p.Hp}/{p.MaxHp}.");return;}
        if(combatUnsafe)
        {Finish(world,map,"blocked","Combat health reserve or unsupported combat update; retreat before another trial.");return;}
        bool SameCornerApproach(WorldNpc n)=>target is not null &&
            (target.X==p.X && n.X==p.X && Math.Sign(target.Y-p.Y)==Math.Sign(n.Y-p.Y)
             || target.Y==p.Y && n.Y==p.Y && Math.Sign(target.X-p.X)==Math.Sign(n.X-p.X));
        if(command.HoldPosition && !PlaytestRestSite.HasSingleApproach(map,world.Doors,p.X,p.Y)
            && RetreatThreats(world).Any(n=>n.Id!=command.Target
            && Math.Abs(n.X-p.X)+Math.Abs(n.Y-p.Y)<=4 && !SameCornerApproach(n)))
        {Finish(world,map,"blocked","Another enemy is closing the corner; escape before both exits are occupied.",reasonCode:"corner-overrun");return;}
        if(target is null || activity.Combat.Death)
        {
            if(command.ApproachOnly)
            {
                if(target is null && command.Kite && command.HuntContinuation)
                    RememberInterruptedPrimaryApproach(command);
                Finish(world,map,"target-unavailable","Approach target disappeared; select anew.");
                return;
            }
            if((command.HuntContinuation && Threatened(world)) || now-activity.Combat.Watch.LastHealthProgress>3000)
                Finish(world,map,"unconfirmed","Target disappeared without a confirmed kill and EXP pair.");
            return;
        }
        if(command.HuntContinuation && command.Kite
            && command.PrimaryDefinitions is {Length:>0} primaries && !primaries.Contains(target.DefinitionId)
            && !world.MovePending && !world.PosturePending && now>=nextStep && now>=activity.Combat.NextPrimaryCheck)
        {
            activity.Combat.NextPrimaryCheck=now+1000;
            if(ReachableKitingPrimary(world,map,command))
            {
                Finish(world,map,"primary-ready","A primary hunt target is reachable; yielding the secondary fight.");
                return;
            }
        }
        if(command.IsolatedFight && !PlaytestFightIsolation.Clear(p.X,p.Y,target.X,target.Y,
            world.Npcs.Where(n=>n.Id!=target.Id && n.DiedMilliseconds is null && npcs.Type(n.DefinitionId) is 1 or 2)
                .Select(n=>(n.X,n.Y)),command.ThreatRadius!.Value))
        {Finish(world,map,"blocked","Another creature entered the clearing area; replan before attacking.",reasonCode:"fight-not-isolated");return;}
        if(command.ApproachOnly)
        {
            if(world.MovePending || world.PosturePending || now<nextStep)return;
            if(activity.Movement.ExpectedX is {} ex && activity.Movement.ExpectedY is {} ey)
            {
                if((p.X,p.Y)!=(ex,ey))
                {
                    if(now-activity.Movement.StepRequestedAt>=7000)
                    {
                        if(Math.Abs(ex-p.X)+Math.Abs(ey-p.Y)==1)huntNavigation.Block(p.X,p.Y,ex,ey,now);
                        Finish(world,map,"target-unreachable","Approach step was refused; choose a fresh target.");
                    }
                    return;
                }
                activity.Movement.ExpectedX=activity.Movement.ExpectedY=null;
            }
            var approach=command.Kite?RangedApproach(world,map,target):CreatureApproach(world,map,target);
            if(approach is null){Finish(world,map,"target-unreachable","No ordinary-floor approach.");return;}
            if(steps>=4 || approach.Value.Steps<=8){Finish(world,map,"approached","Approach burst completed; select from fresh observations.");return;}
            if(approach.Value.Direction is {} direction && world.RequestMove(direction))
            {
                activity.Movement.ExpectedX=p.X+(direction==1?-1:direction==3?1:0);activity.Movement.ExpectedY=p.Y+(direction==2?-1:direction==0?1:0);
                activity.Movement.StepRequestedAt=now;nextStep=now+300;steps++;
            }
            return;
        }
        if(command.Kite && activity.Movement.ExpectedX is {} kiteX && activity.Movement.ExpectedY is {} kiteY
            && !world.MovePending && now-activity.Movement.StepRequestedAt>=300)
        {
            if(PlaytestMovementRecovery.SettledAtOrigin(activity.Movement.StepOriginX,
                activity.Movement.StepOriginY,kiteX,kiteY,p.X,p.Y,world.MovePending))
                RememberRefusedEscapeStep(world.CurrentMapId,world.SceneRevision,p.X,p.Y,kiteX,kiteY,now);
            activity.Movement.ExpectedX=activity.Movement.ExpectedY=null;
        }
        if(HuntProgressWatch.BatchReady(activity.Combat.Attacks,command.AttackBatchSize,command.HealAtMissingHp,p.MaxHp-p.Hp) && now>=nextStep)
        {
            if(world.MovePending || world.PosturePending)return;
            Finish(world,map,CanResumeCreature(world,target) && now-activity.Combat.Watch.LastHealthProgress<=12000?"approached":"target-stalled",
                "Requested attack batch finished; reconcile health and target before continuing.");
            return;
        }
        if(FightStallCause(world,now) is {} stall)
        {
            if(command.HuntContinuation)
            {
                // Let the shared engine finish its bounded position reconciliation.
                // A pending move is not permission to send another correction.
                if(world.MovePending || world.PosturePending)return;
                // A rounded 0% is not proof of death. Give the final hit time to
                // settle before handing an owned, still-live target to the next batch.
                if(stall=="attack-limit" && target.HealthPercent==0
                    && now-activity.Combat.Watch.LastHealthProgress<1000)return;
                if(stall=="attack-limit" && CanResumeCreature(world,target)
                    && now-activity.Combat.Watch.LastHealthProgress<=12000)
                {
                    Finish(world,map,"approached","Fight batch complete with confirmed damage; select from fresh observations.");
                    return;
                }
                Finish(world,map,"target-stalled",$"No confirmed progress ({stall}); defer target and replan.");
            }
            else Finish(world,map,"blocked","Attack/progress budget exhausted; no automatic retry.");
            return;
        }
        if(world.MovePending || world.PosturePending || now<nextStep)return;
        if(command.Kite && PlaytestKiting.OtherThreatNear(p.X,p.Y,world.Npcs
            .Where(n=>n.Id!=command.Target && n.DiedMilliseconds is null
                && RetreatThreatRules.IsThreat(n,p.Id,now,npcs.Type(n.DefinitionId)==2))
            .Select(n=>(n.X,n.Y))))
        {
            // Reposition before firing. The existing ranged route excludes all
            // other threats, the target's melee ring, portals and cramped tiles.
            // Health, progress and pending-action guards above still apply.
            if((RangedApproach(world,map,target)?.Direction ?? RangedEscape(world,map,target)) is {} escape)
            {
                RequestKiteStep(world,p,escape,now);
                return;
            }
            Finish(world,map,"blocked","Another threat entered ranged combat space with no safe separation route; retreat.");return;
        }
        var dx=target.X-p.X;var dy=target.Y-p.Y;
        var range=command.AttackRange ?? 1;
        var distance=Math.Abs(dx)+Math.Abs(dy);
        var facing=dx<0?1:dx>0?3:dy<0?2:0;
        if(distance>=range)activity.Combat.CloseShotUsed=false;
        // A close shot may use an opening, but never delay it to turn or wait
        // for cooldown. Require an available straight step back to full range.
        var closeShot=command.Kite && range==3 && distance==2
            && PlaytestKiting.CanFire(dx,dy,range,true)
            && !activity.Combat.CloseShotUsed && p.Direction==facing
            && now>=activity.Combat.NextKiteAttack
            && RangedEscape(world,map,target)==(facing+2)%4;
        if(command.Kite && ((!closeShot && distance!=range)
            || !PlaytestKiting.CanFire(dx,dy,range,true) || !ClearNpcShot(world,target,p.X,p.Y)))
        {
            var direction=RangedApproach(world,map,target)?.Direction ?? RangedEscape(world,map,target);
            if(direction is {} escape)
            {
                RequestKiteStep(world,p,escape,now);
                return;
            }
            // A ranged kite must not silently turn into a melee damage trial.
            // Retain the target/evidence, then let native escape and fresh target
            // selection find a new opening instead of charging or trading hits.
            Finish(world,map,"target-stalled","No safe ranged separation route; disengaging to replan.");return;
        }
        if(PlaytestKiting.CanFire(dx,dy,range,command.Kite))
        {
            // A stationary melee hunt can use the same readiness gate as
            // boxed defense, including the engine's actual last send time.
            var heldMelee=command.HuntContinuation && command.HoldPosition && !command.Kite && range==1;
            if(p.Direction!=facing){world.RequestFace(facing,interaction:true);nextStep=now+150;}
            else if((!heldMelee || world.CanRepeatAttack)
                && (!command.Kite || now>=activity.Combat.NextKiteAttack && world.CanRepeatAttack)
                && world.RequestAttack(interaction:true))
            {
                activity.Combat.Attacks++;activity.Combat.NextKiteAttack=now+RechargedWorldState.AttackIntervalMilliseconds;
                if(closeShot)activity.Combat.CloseShotUsed=true;
                if(command.Kite)
                    activity.Combat.PendingBowSample=(distance,
                        target.Hits.Where(h=>h.AttackerId==p.Id).Select(h=>h.StartedMilliseconds).DefaultIfEmpty(-1).Max(),now);
                // Preserve attack cadence without forcing movement to wait for
                // the whole attack interval when the enemy closes the gap.
                nextStep=now+(command.Kite?150:heldMelee?RechargedWorldState.AttackIntervalMilliseconds:650);
            }
            return;
        }
        // A corner-clearing fight waits for the selected pursuer to enter reach.
        // It must never chase out of the reviewed choke point. Existing health,
        // ownership, kill evidence and bounded progress guards above still apply.
        if(command.HoldPosition)return;
        var route=CreatureApproach(world,map,target);
        if(activity.Combat.Attacks==0 && route is {} primaryRoute && (command.OpportunityDefinitions ?? (command.OpportunityDefinition is {} one ? [one] : [])) is {Length:>0} extras
            && NearbyOpportunity(world,map,target,extras,primaryRoute.Steps,command.ExcludeTargets,command.MinFightHp) is {} opportunity)
        {
            Finish(world,map,"opportunity","Nearby approved creature on the approach route.",opportunity);
            return;
        }
        if(route?.Direction is {} next)
        {
            if(world.RequestMove(next))nextStep=now+300;
            return;
        }
        Finish(world,map,"target-unreachable","No ordinary-floor route to the selected creature.");
    }

}

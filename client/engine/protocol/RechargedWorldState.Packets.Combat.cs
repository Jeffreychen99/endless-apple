using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private bool? ApplyCombatPackets(ReadOnlySpan<byte> packet)
    {
        if (packet[0] == 35 && packet[1] == 220)
        {
            IReadOnlyList<NpcAttack> attacks;
            var now = NowMilliseconds;
            try { attacks=NpcAttack.Parse(packet); } // Validate all records before mutation.
            catch(InvalidDataException error)
            {
                // An unsupported nearby combat effect must not disconnect the player.
                // Retain known values, record only normalized schema diagnostics, and
                // recover authoritative own-player HP instead of guessing damage.
                NpcCombatIssue=error.Message;
                if(now>=nextCombatRecovery)
                {
                    nextCombatRecovery=now+5000;
                    missingPlayers=missingPlayers.Append(playerId).Distinct().ToArray();
                }
                return true;
            }
            // Current 516cf2 and 516dd2 set eight actor ticks for an NPC attack.
            long? healthUntil=DesktopActorTiming?ActorTickDeadline(now,8*ActorTickMilliseconds):null;
            var changed = false;
            foreach (var attack in attacks)
            {
                ObserveMissingNpc(attack.NpcId,attack.TargetKind==1 && attack.TargetId==playerId);
                var animate=attack.Animate && attack.Direction is >=0 and <=3;
                if (npcs.TryGetValue(attack.NpcId,out var source) && source.DiedMilliseconds is null)
                {
                    if(animate)StartNpcAttackSound(source,now);
                    npcs[source.Id] = source with
                    {
                        AttackTargetKind=attack.TargetKind,AttackTargetId=attack.TargetId,AttackObservedMilliseconds=now,
                        Direction=animate?attack.Direction:source.Direction,
                        AttackStartedMilliseconds=animate?now:source.AttackStartedMilliseconds,
                        DesktopAttackTiming=animate?DesktopActorTiming:source.DesktopAttackTiming,
                        StatusMode=animate?2:source.StatusMode,
                        StatusStartedMilliseconds=animate && source.StatusMode!=2?now:source.StatusStartedMilliseconds,
                    };
                    changed = true;
                }
                // Damage remains authoritative even if the attacking NPC is outside our snapshot.
                // Desktop515002..515033 applies own HP independently of map
                // sprite presence. Retain the confirmed character's vitals while
                // loading; never resurrect an old sprite in the destination.
                var target=attack.TargetKind==1?actors.GetValueOrDefault(attack.TargetId)
                    ??(attack.TargetId==playerId && TransitionPending?transitionPlayer:null):null;
                if (target is not null)
                {
                    if(target.Id==playerId && attack.Damage>0)ReleaseCutsceneForCombat();
                    var damaged = target with
                    {
                        // Current515002..515033 subtracts damage only from the local player's known HP.
                        Hp = target.Id==playerId ? Math.Max(0,target.Hp-attack.Damage) : target.Hp,
                        HealthPercent = attack.HealthPercent,HealthBarUntilMilliseconds=healthUntil,
                        Speech=attack.HealthPercent==0?null:target.Speech,
                        Hits = RecentHits(target.Hits,attack.Damage,now,npcSourceId:attack.NpcId)
                    };
                    if(target.Id==playerId && Player is null)transitionPlayer=damaged;
                    else actors[target.Id]=damaged;
                    changed = true;
                }
                else if (attack.TargetKind==2 && npcs.TryGetValue(attack.TargetId,out var victim) && victim.DiedMilliseconds is null)
                {
                    if(attack.HealthPercent==0)ScheduleNpcDeathSound(victim,now);
                    npcs[victim.Id] = victim with
                    {
                        HealthPercent = Math.Min(100,attack.HealthPercent),
                        HealthBarUntilMilliseconds=healthUntil,
                        DiedMilliseconds = attack.HealthPercent==0 ? now : null,
                        DesktopDeathTiming=attack.HealthPercent==0 && DesktopActorTiming,
                        Hits = RecentHits(victim.Hits,attack.Damage,now)
                    };
                    changed = true;
                }
            }
            return changed;
        }
        if (packet[0] == 46 && packet[1] == 220)
        {
            var combat = NpcCombat.Parse(packet); // Validate the entire batch before changing state.
            if(combat.AttackerId==playerId && combat.Outcomes.Count>0)ActionLatency?.Confirm(WorldTimedAction.Attack,SceneRevision,NowMilliseconds);
            PurgeDeadNpcs();
            var now = NowMilliseconds;
            // Current 515a06 sets four actor ticks for player strikes.
            long? healthUntil=DesktopActorTiming?ActorTickDeadline(now,4*ActorTickMilliseconds):null;
            var changed = false;
            foreach (var hit in combat.Outcomes)
            {
                if (!npcs.TryGetValue(hit.NpcId,out var npc) || npc.DiedMilliseconds != null) continue;
                if(hit.Killed)ScheduleNpcDeathSound(npc,now);
                npcs[hit.NpcId] = npc with
                {
                    HealthPercent = hit.HealthPercent,
                    HealthBarUntilMilliseconds=healthUntil,
                    DiedMilliseconds = hit.Killed ? now : null,
                    DesktopDeathTiming=hit.Killed && DesktopActorTiming,
                    Hits = npc.Hits.Where(h=>now-h.StartedMilliseconds<1200).TakeLast(7)
                        .Append(new CombatHit(hit.Damage,now,(hit.Flags&4)!=0,combat.AttackerId){KillingBlow=hit.Killed}).ToArray()
                };
                changed = true;
            }
            return changed;
        }
        return null;
    }
}

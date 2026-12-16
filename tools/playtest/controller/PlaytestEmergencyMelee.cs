using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.Playtest;

public static class PlaytestEmergencyMelee
{
    // A fixed route cost is useful for the distant part of a return.
    // Recheck the next few tiles against the live pack before committing.
    public static bool ClearReturnStep(int x,int y,IReadOnlyList<(int X,int Y)> threats)
    {
        var close=0;
        foreach(var n in threats)
        {
            var gap=Math.Abs(n.X-x)+Math.Abs(n.Y-y);
            if(gap<=1 || gap==2 && ++close>=2)return false;
        }
        return true;
    }

    public static bool ApproachHasRoom(int x,int y,IReadOnlyList<(int X,int Y)> threats,
        Func<int,int,bool> open)
    {
        if(threats.Count(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=8)<2)return true;
        return new[]{(0,1),(-1,0),(0,-1),(1,0)}.Count(d=>open(x+d.Item1,y+d.Item2)
            && threats.All(n=>Math.Abs(n.X-x-d.Item1)+Math.Abs(n.Y-y-d.Item2)>1))>=2;
    }
    public static WorldNpc? Target(IEnumerable<WorldNpc> threats,int playerId,int x,int y,
        IReadOnlySet<int> allowed,long now,int? preferred=null)
        =>threats.Where(n=>allowed.Contains(n.DefinitionId) && n.DiedMilliseconds is null
            && Math.Abs(n.X-x)+Math.Abs(n.Y-y)==1
            && !RetreatThreatRules.IsContested(n,playerId,now,allowRetaliation:true))
            .OrderBy(n=>n.Id==preferred?0:1).ThenBy(n=>n.HealthPercent??100).ThenBy(n=>n.Id).FirstOrDefault();
}

// Count only accepted swing requests on the same trapped tile. A missing HP
// report is different from a confirmed miss or a slow but responsive fight.
public sealed class BoxedCombatWatch
{
    private (int Scene,int X,int Y,int Id)? key;
    private long started,lastSwing;
    private int swings;

    public void Record(int scene,int x,int y,WorldNpc target,long now)
    {
        if(key!=(scene,x,y,target.Id) || now-lastSwing>3000)
        {
            key=(scene,x,y,target.Id);
            started=now;
            swings=0;
        }
        lastSwing=now;
        swings++;
    }

    public bool Unconfirmed(int scene,int x,int y,WorldNpc target,long now,long lastDamage)
        =>key==(scene,x,y,target.Id) && swings>=12 && now-lastSwing<=3000
            && now-started>=12000 && lastDamage>=started
            && target.HealthPercent is null && target.DiedMilliseconds is null
            && !target.Hits.Any(h=>h.StartedMilliseconds>=started);
}

public sealed partial class PlaytestController
{
    private sealed class EmergencyKill(long id,int map,int definition,int x,int y,HashSet<int> existing,long at)
    {
        public long Id=id,At=at;public int Map=map,Definition=definition,X=x,Y=y;
        public HashSet<int> Existing=existing;
        public List<WorldGroundItem> Drops=[];
    }
    private (int Map,int Scene,int Target,HashSet<int> Existing)? emergencyTarget;
    private readonly List<EmergencyKill> emergencyKills=[];
    private long emergencyKillId,nextEmergencyAttack;
    private readonly BoxedCombatWatch boxedCombat=new();
    private object EmergencyCombatObservation()=>emergencyKills.Select(k=>new {
        id=k.Id,mapId=k.Map,definitionId=k.Definition,x=k.X,y=k.Y,drops=k.Drops});

    // Expire only a matching attacker's rest veto. Quiet time, terrain,
    // separation, health limits and accumulated damage are independent.
    private void ConfirmHeldAttacker(RechargedWorldState world,WorldMap map,int target,int definition,long now)
    {
        if(manualControl || miningTelemetry || stopWhenSafe || world.MovePending || world.TransitionPending
            || world.NpcCombatIssue is not null || emergencyMeleeMap!=world.CurrentMapId
            || !emergencyMeleeDefinitions.Contains(definition) || world.Player is not {} p
            || !PlaytestRestSite.IsTerrain(map,p.X,p.Y))return;
        if(damageArea.ConfirmHeldKill(world.CurrentMapId,world.SceneRevision,p.X,p.Y,target,now))
            output(System.Text.Json.JsonSerializer.Serialize(new {status="held-attacker-defeated",target}));
        else if(damageArea.Contains(world.CurrentMapId,world.SceneRevision,p.X,p.Y,now))
            output(System.Text.Json.JsonSerializer.Serialize(new {status="held-rest-guard",target,cause=damageArea.GuardReason(p.X,p.Y)}));
    }

    private void ObserveEmergencyCombat(RechargedWorldState world,WorldMap map,long now)
    {
        if(emergencyTarget is {} tracked)
        {
            if(tracked.Map!=world.CurrentMapId || tracked.Scene!=world.SceneRevision)emergencyTarget=null;
            else if(world.Npcs.FirstOrDefault(n=>n.Id==tracked.Target) is {DiedMilliseconds:not null} dead)
            {
                var killedByUs=dead.Hits.Any(h=>h.KillingBlow && h.AttackerId==world.Player?.Id);
                if(killedByUs)
                {
                    emergencyKills.Add(new(++emergencyKillId,world.CurrentMapId,dead.DefinitionId,dead.X,dead.Y,tracked.Existing,now));
                    if(emergencyKills.Count>64)emergencyKills.RemoveAt(0);
                    output(System.Text.Json.JsonSerializer.Serialize(new {status="emergency-kill",killRevision=emergencyKillId,
                        mapId=world.CurrentMapId,definitionId=dead.DefinitionId,x=dead.X,y=dead.Y}));
                }
                emergencyTarget=null;
                if(killedByUs && !stopWhenSafe && world.Player is {} p
                    && p.Hp>emergencyMeleeReserve && CanHandOffLoot(p,emergencyMeleeReserve,0,now))
                {
                    if(Math.Abs(dead.X-p.X)+Math.Abs(dead.Y-p.Y)==1
                        && PlaytestRestSite.HasSingleApproach(map,world.Doors,p.X,p.Y))
                        ConfirmHeldAttacker(world,map,dead.Id,dead.DefinitionId,now);
                    activity.Recovery.End();activity.Loot.Begin(emergencyMeleeReserve);
                    handoffDamage=lastDamage;huntHandoffUntil=now+3000;idleNotBefore=now+3000;
                    RetreatDiagnostic(world,"safe","emergency-loot");
                }
            }
        }
        foreach(var kill in emergencyKills.Where(k=>k.Map==world.CurrentMapId && now-k.At<30000))
            foreach(var drop in world.GroundItems.Where(d=>d.X==kill.X && d.Y==kill.Y && !kill.Existing.Contains(d.Id)))
                if(!kill.Drops.Any(d=>d.Id==drop.Id))kill.Drops.Add(drop);
    }

    private bool ConfigureEmergencyMelee(RechargedWorldState world,PlaytestCommand command)
    {
        if(command.EmergencyMeleeDefinitions is not {} emergency || world.Player is not {} player
            || command.MapId!=world.CurrentMapId || command.Op is not ("walk" or "fight" or "recover")
            || emergency.Length>32 || emergency.Any(id=>id<=0)
            || emergency.Length>0 && (command.RecoveryMeleeLoadout is not {Length:2} gear || gear.Any(id=>id<=0)))return false;
        emergencyMeleeMap=world.CurrentMapId;emergencyMeleeDefinitions=emergency.ToHashSet();
        emergencyMeleeReserve=command.CombatReserveHp??(int)Math.Ceiling(player.MaxHp*.5);
        emergencyMeleeWeapon=command.RecoveryMeleeLoadout?.ElementAtOrDefault(0)??0;
        emergencyMeleeShield=command.RecoveryMeleeLoadout?.ElementAtOrDefault(1)??0;
        return true;
    }

    private bool FightBlockedEscape(RechargedWorldState world,long now)
    {
        if(stopWhenSafe || manualControl || emergencyMeleeMap!=world.CurrentMapId || emergencyMeleeDefinitions.Count==0
            || world.Player is not {Hp:>0,Sitting:false} p || !world.Entered || world.TransitionPending
            || world.MovePending || world.MovementRecoveryPending || world.PosturePending || world.EquipmentPending
            || world.ItemUsePending || world.StatSpendPending || world.PendingPickup is not null
            || world.InventoryUnsupported || world.NpcCombatIssue is not null || world.CutsceneInputLocked
            || world.Equipment?.ItemId(EquipmentSlot.Weapon)!=emergencyMeleeWeapon
            || world.Equipment?.ItemId(EquipmentSlot.Shield)!=emergencyMeleeShield
            || PlaytestKiting.BowRange(emergencyMeleeWeapon) is not null)return false;
        var target=PlaytestEmergencyMelee.Target(RetreatThreats(world),p.Id,p.X,p.Y,emergencyMeleeDefinitions,now,emergencyTarget?.Target);
        if(target is null)return false;
        // No health-floor rejection here: when boxed in, doing nothing is lethal.
        // This opt-in never pursues or equips. Escape is checked before
        // every swing; killing a blocker is a means to reopening a route.
        if(now<nextEmergencyAttack)return true;
        var direction=target.X<p.X?1:target.X>p.X?3:target.Y<p.Y?2:0;
        if(p.Direction!=direction)
        {
            if(world.RequestFace(direction))nextEmergencyAttack=now+100;
            return true;
        }
        if(world.CanRepeatAttack && CanRefreshRecovery(world)
            && boxedCombat.Unconfirmed(world.SceneRevision,p.X,p.Y,target,now,lastDamage))
        {
            RetreatDiagnostic(world,"retreat-blocked","boxed-combat-unconfirmed");
            throw new SessionRecoveryException(SessionFailureCause.CombatConfirmationTimeout,
                "No target feedback while trapped and taking damage. Reconcile in a fresh session.");
        }
        if(world.CanRepeatAttack && world.RequestAttack())
        {
            boxedCombat.Record(world.SceneRevision,p.X,p.Y,target,now);
            if(emergencyTarget is not {} prior || prior.Target!=target.Id)
                emergencyTarget=(world.CurrentMapId,world.SceneRevision,target.Id,world.GroundItems.Select(d=>d.Id).ToHashSet());
            nextEmergencyAttack=now+RechargedWorldState.AttackIntervalMilliseconds;
            RetreatDiagnostic(world,"emergency-attack","boxed-melee",direction);
        }
        return true;
    }
}

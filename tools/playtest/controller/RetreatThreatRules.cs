using Endless.Apple.Protocol;
namespace Endless.Apple.Playtest;

/// <summary>Retaliation is danger even when the creature is normally passive.</summary>
public static class RetreatThreatRules
{
    public static bool RecentlyAttackedPlayer(WorldNpc npc,int playerId,long now)
        => npc.DiedMilliseconds is null && npc.AttackTargetKind==1 && npc.AttackTargetId==playerId
            && npc.AttackObservedMilliseconds is {} hit && now>=hit && now-hit<=15000;

    public static bool IsThreat(WorldNpc npc,int playerId,long now,bool aggressive,int? retreatTarget=null)
        => npc.DiedMilliseconds is null && (aggressive || npc.Id==retreatTarget
            || RecentlyAttackedPlayer(npc,playerId,now));

    public static bool IsContested(WorldNpc npc,int? playerId,long now,bool allowRetaliation=false)
        => npc.Hits.Any(hit=>hit.AttackerId is {} attacker && attacker!=playerId)
            && !(allowRetaliation && playerId is {} id && RecentlyAttackedPlayer(npc,id,now));

    public static bool ClosesOnPlayer(WorldNpc npc,(int X,int Y) previous,WorldActor player,
        IEnumerable<WorldActor> actors)
    {
        if(Math.Abs(npc.X-previous.X)+Math.Abs(npc.Y-previous.Y)!=1)return false;
        int Before(WorldActor actor)=>Math.Abs(previous.X-actor.X)+Math.Abs(previous.Y-actor.Y);
        int After(WorldActor actor)=>Math.Abs(npc.X-actor.X)+Math.Abs(npc.Y-actor.Y);
        return After(player)<Before(player) && !actors.Any(actor=>actor.Id!=player.Id
            && Before(actor)<=Math.Max(12,Before(player)) && After(actor)<Before(actor));
    }

    // Only current-fight damage and a still-recent hit may raise the live margin.
    public static int ActiveHealthFloor(int reserve,int fightHit,int lastHit,long damageAgeMs)
        =>HealthFloor(reserve,Math.Max(fightHit,damageAgeMs is >=0 and <=3000?lastHit:0));

    public static int HealthFloor(int reserve,int largestHit)
        =>(int)Math.Min(int.MaxValue,Math.Max((long)reserve+largestHit,2L*largestHit));
}

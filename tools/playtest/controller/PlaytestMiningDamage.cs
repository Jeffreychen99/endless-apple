using Endless.Apple.Protocol;
namespace Endless.Apple.Playtest;

/// <summary>Observed damage phase and possible attackers; proximity alone never assigns blame.</summary>
public static class PlaytestMiningDamage
{
    public static string Phase(bool escaping,bool mining,bool baiting,string? operation)
        =>escaping?"escape":baiting?"baiting":mining?(operation=="gather"?"mining":"approach")
            :operation is "sit" or "stand"?"healing":operation=="walk"?"travel":"idle";

    public static WorldNpc[] Candidates(IEnumerable<WorldNpc> npcs,int playerId,long now)
        =>npcs.Where(n=>n.DiedMilliseconds is null && n.AttackTargetKind==1 && n.AttackTargetId==playerId
            && n.AttackObservedMilliseconds is {} at && now>=at && now-at<=750)
            .OrderByDescending(n=>n.AttackObservedMilliseconds).Take(16).ToArray();
}

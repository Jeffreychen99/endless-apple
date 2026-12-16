using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public static class PlaytestFightEligibility
{
    public static bool CanTarget(int? type,NpcReferenceStats? stats,WorldNpc target,int playerId,long now)
        =>type is 1 or 2 || type==15 && stats is {Hp:>0}
            && target.AttackTargetKind==1 && target.AttackTargetId==playerId
            && target.AttackObservedMilliseconds is {} observed && now>=observed && now-observed<=15000;
}

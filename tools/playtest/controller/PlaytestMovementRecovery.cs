namespace Endless.Apple.Playtest;

/// <summary>Shared refusal evidence for travel, bait, hunting and emergency escape.</summary>
public sealed class EscapeRefusals
{
    private (int Map,int Scene,int X,int Y)? origin;
    private long last;
    private int count;

    public void Record(int map,int scene,int x,int y,long now)
    {
        if(origin!=(map,scene,x,y) || now-last>=15000)count=0;
        origin=(map,scene,x,y);
        last=now;
        count++;
    }

    public bool NeedsRefresh(int map,int scene,int x,int y,long now,bool threatened,bool requireRest)
        =>origin==(map,scene,x,y) && now-last is >=0 and <15000
            && (threatened || requireRest && count>=2);
}

public static class PlaytestMovementRecovery
{
    public static bool CanResumeHunt(bool settled,bool stopping,int hp,int maxHp,
        int resumeHp,int reserveHp,int largestHit,long damageAgeMs,int attackSteps,bool room)
        =>settled && !stopping && maxHp>0 && resumeHp>Math.Ceiling(maxHp*.25)
            && resumeHp<=maxHp && reserveHp>=Math.Ceiling(maxHp*.10) && reserveHp<resumeHp
            && hp>=resumeHp && hp<=maxHp && largestHit>=0 && hp>RetreatThreatRules.HealthFloor(reserveHp,largestHit)
            && damageAgeMs>=3000 && attackSteps>=5 && room;

    public static double TravelHealthFloor(int minimumHp,int recentHit,long damageAgeMs)
        =>Math.Max(minimumHp,damageAgeMs is >=0 and <=3000?recentHit*2.0:0);

    public static bool CanResumeTravel(bool ordinaryTravel,bool requiresRest,bool stopping,bool settled,
        int hp,int maxHp,int largestHit,long damageAgeMs,bool directContinuation=false)
        =>ordinaryTravel && !requiresRest && !stopping && settled && maxHp>0 && (damageAgeMs>=3000 || directContinuation)
            && hp>=Math.Max(Math.Ceiling(maxHp*.70),largestHit*2.0+1);

    // An explicit NPC interaction is work, not idle loitering. Proximity alone
    // must not interrupt a keyed reply; actual incoming damage still escapes.
    public static bool ShouldEscapeIdle(bool newDamage,bool idleDeadlineReached,bool meleeThreat,bool dialogueActive)
        =>newDamage || idleDeadlineReached && meleeThreat && !dialogueActive;

    public static bool CombatTile(int tileType)=>tileType is not (>=20 and <=24);

    // A conveyor can carry a confirmed player past the requested tile. This is
    // a new position, not evidence that the original movement should be retried.
    public static bool SettledConveyorDisplacement(int originX,int originY,int targetX,int targetY,
        int actualX,int actualY,bool pending,long elapsedMs,int sourceType,int targetType)
        =>!pending && elapsedMs>=300 && (actualX,actualY)!=(originX,originY)
            && (actualX,actualY)!=(targetX,targetY)
            && !(originX==targetX && actualX==originX && actualY>=Math.Min(originY,targetY) && actualY<=Math.Max(originY,targetY)
                || originY==targetY && actualY==originY && actualX>=Math.Min(originX,targetX) && actualX<=Math.Max(originX,targetX))
            && (sourceType is >=20 and <=24 || targetType is >=20 and <=24);

    public static bool SettledAtOrigin(int originX,int originY,int targetX,int targetY,
        int actualX,int actualY,bool pending)
        =>!pending && (actualX,actualY)==(originX,originY)
            && Math.Abs(targetX-originX)+Math.Abs(targetY-originY)==1;
}

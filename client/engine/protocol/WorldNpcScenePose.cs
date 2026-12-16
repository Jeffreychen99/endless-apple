namespace Endless.Apple.Protocol;

/// <summary>ESS14/15 special NPC pose. Current6367cc..636843 updates at100ms.</summary>
public sealed record WorldNpcScenePose(long StartedMilliseconds,int CounterLimit)
{
    public bool Active(long now)
    {
        if(now<StartedMilliseconds)return false;
        var tick=(now-StartedMilliseconds)/100;
        // First update installs the pose with counter0. A counter already above
        // the limit clears it on the next update. Scene cleanup may end it first.
        return tick>=1 && tick<(long)Math.Max(2,CounterLimit)+3;
    }
}

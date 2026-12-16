using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Bounded local presentation; no request, cost, cooldown or outcome rules.</summary>
public static class CharacterCastPresentation
{
    // Current4071b9..4071c6 installs a5ms timer;40b4a5..40b518 calls
    // actor updates every20ticks.5b406c clamps pose count to2. After the
    // first composed frame,5a9437..5a94b9 advances -1,0,1,2,3 then clears
    // on the next100ms tick:400..500ms depending on desktop tick phase.
    // Mobile uses the upper bound from dispatch, independent of redraw rate,
    // so delayed/background renders cannot replay an old pose.
    public const int DurationMilliseconds=500;
    public static bool Visible(WorldActor actor,long now)=>!actor.Sitting && !actor.Dead
        && actor.CastStartedMilliseconds is {} started && now>=started && now-started<DurationMilliseconds;
}

using Endless.Apple.Protocol;

namespace Endless.Apple.Playtest;

public static class PlaytestGatherCadence
{
    public static bool Valid(int milliseconds)=>milliseconds>=RechargedWorldState.AttackIntervalMilliseconds && milliseconds<=3000;
    public static int Interval(int? milliseconds)=>milliseconds is null?1500:Valid(milliseconds.Value)?milliseconds.Value:throw new ArgumentOutOfRangeException(nameof(milliseconds));
}

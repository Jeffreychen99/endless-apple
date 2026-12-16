namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Keep the production timestamp epoch used by artwork/other immutable snapshots.
    // Fixtures may replace both monotonic elapsed time and Task.Delay scheduling.
    public bool DesktopActorTiming {get;set;}
    // The official timer advances all actors together, once per 20 five-ms ticks.
    public const int ActorTickMilliseconds=100;
    public static long ActorTickDeadline(long start,long duration)=>start-start%ActorTickMilliseconds+duration;
    private readonly long timeEpoch=Environment.TickCount64;
    private readonly long timeStarted=timeProvider?.GetTimestamp()??0;
    internal long NowMilliseconds=>timeProvider is null?Environment.TickCount64
        :timeEpoch+(long)timeProvider.GetElapsedTime(timeStarted).TotalMilliseconds;
    private Task SessionDelay(TimeSpan delay,CancellationToken token)=>timeProvider is null
        ?Task.Delay(delay,token):Task.Delay(delay,timeProvider,token);
    private Task SessionDelay(int milliseconds,CancellationToken token)=>SessionDelay(TimeSpan.FromMilliseconds(milliseconds),token);
}

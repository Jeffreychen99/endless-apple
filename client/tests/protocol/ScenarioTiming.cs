using System.Diagnostics;

internal sealed record ScenarioCost(string Name,string Clock,double ElapsedMilliseconds);

/// <summary>Sequential suite runner owns the sink; individual async fixtures own scopes.</summary>
internal static class ScenarioTiming
{
    private static List<ScenarioCost>? current;
    public static void BeginSuite()=>current=[];
    public static ScenarioCost[] Snapshot()=>current?.ToArray()??[];
    public static IDisposable Measure(string name,string clock)=>new Scope(current,name,clock);
    private sealed class Scope(List<ScenarioCost>? sink,string name,string clock) : IDisposable
    {
        private readonly Stopwatch watch=Stopwatch.StartNew();
        public void Dispose()=>sink?.Add(new(name,clock,watch.Elapsed.TotalMilliseconds));
    }
}

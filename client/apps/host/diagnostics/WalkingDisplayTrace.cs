#if DEBUG || FRAME_PROFILE
using CoreAnimation;
using Foundation;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

// Samples the assigned image at display opportunities, including opportunities
// where no new raster arrives. This is not a physical display scanout measurement.
internal sealed class WalkingDisplayTrace:IDisposable
{
    private readonly CADisplayLink link;
    private readonly Func<bool> held;
    private readonly List<(double At,double X,double Y,double Render,long AssignedAt,int Gc0,int Gc1,int Gc2,long CallbackAt,long WorkerReady,long ContinuedAt,double Target)> samples=new(2048);
    private ScenePosition? position;
    private double began,lastRender;
    private long assignedAt,workerReadyAt,continuedAt;
    internal void WorkerReady(long ready,long continued){workerReadyAt=ready;continuedAt=continued;}
    private bool wasHeld;
    internal string Summary {get;private set;}="";
    internal WalkingDisplayTrace(Func<bool> held)
    {
        this.held=held;link=CADisplayLink.Create(Tick);
        link.AddToRunLoop(NSRunLoop.Main,NSRunLoopMode.Common);
    }
    internal void Assigned(ScenePosition? value,WorldFrameOutput frame){position=value;lastRender=frame.RenderMilliseconds;assignedAt=Environment.TickCount64;}
    private void Tick()
    {
        var active=held();var now=link.Timestamp;
        if(active && !wasHeld){samples.Clear();began=now;}
        if(active && now-began>.6 && position is {} p && samples.Count<2048)samples.Add((now,p.X,p.Y,lastRender,assignedAt,GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2),System.Diagnostics.Stopwatch.GetTimestamp(),workerReadyAt,continuedAt,link.TargetTimestamp));
        if(!active && wasHeld && samples.Count>0)
        {
            var runs=new List<int>();var run=1;
            for(var i=1;i<samples.Count;i++)
                if(samples[i].X==samples[i-1].X && samples[i].Y==samples[i-1].Y)run++;
                else{runs.Add(run);run=1;}
            runs.Add(run);
            Summary=$"display samples {samples.Count}; image holds {string.Join(',',runs.GroupBy(n=>n).OrderBy(g=>g.Key).Select(g=>$"{g.Key}x{g.Count()}"))}";
            var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WalkingTraces");Directory.CreateDirectory(directory);
            File.WriteAllLines(Path.Combine(directory,$"display-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.tsv"),
                new[]{"seconds\tx\ty\trenderMs\tassignedAtMs\tgc0\tgc1\tgc2\tcallbackTicks\tworkerReadyTicks\tcontinuedTicks\ttargetSeconds\tclockFrequency"}.Concat(samples.Select(s=>$"{s.At:F6}\t{s.X:F6}\t{s.Y:F6}\t{s.Render:F3}\t{s.AssignedAt}\t{s.Gc0}\t{s.Gc1}\t{s.Gc2}\t{s.CallbackAt}\t{s.WorkerReady}\t{s.ContinuedAt}\t{s.Target:F6}\t{System.Diagnostics.Stopwatch.Frequency}")));
            Console.WriteLine("WALKING_DISPLAY "+Summary);
        }
        wasHeld=active;
    }
    public void Dispose(){link.Invalidate();link.Dispose();}
}
#endif

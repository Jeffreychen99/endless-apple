#if DEBUG || FRAME_PROFILE
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.InteropServices;
using CoreAnimation;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Bounded offline-preview telemetry. Display callbacks are opportunities, not proof of photons onscreen.</summary>
internal sealed class FrameProfileRecorder : IDisposable
{
    private readonly List<WorldFrameOutput> frames=[];
    private readonly List<double> assignments=[],intervals=[],displayIntervals=[],assignmentToCallback=[];
    private readonly CADisplayLink displayLink;
    private readonly NSObject resignObserver,activeObserver;
    private readonly string scenario,path;
    private double windowStart=Now,lastAssignment,lastCallback;
    private double? awaitingCallback;
    private bool active=true;
    private int window,lifecycleResets;
    private double? previousCpu;
    private static double Now=>Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
    public FrameProfileRecorder(string scenario)
    {
        this.scenario=scenario;
        var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FrameProfiles");
        Directory.CreateDirectory(directory);path=Path.Combine(directory,$"{scenario}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.jsonl");
        // Create the run immediately so a suspended/empty run cannot be
        // mistaken for a stale previous report during device collection.
        File.WriteAllText(path,string.Empty);
        Console.WriteLine("FRAME_PROFILE_PATH "+path);
        previousCpu=ProcessUsage().Cpu;
        resignObserver=UIApplication.Notifications.ObserveWillResignActive((_,_)=>SetActive(false));
        activeObserver=UIApplication.Notifications.ObserveDidBecomeActive((_,_)=>SetActive(true));
        displayLink=CADisplayLink.Create(DisplayTick);displayLink.AddToRunLoop(NSRunLoop.Main,NSRunLoopMode.Common);
    }
    public void SetActive(bool value)
    {
        if(active==value)return;
        active=value;lastAssignment=lastCallback=0;awaitingCallback=null;lifecycleResets++;
        // Suspension is not a frame hitch. Start a fresh active measurement window
        // even when the async preview loop did not run before the app was suspended.
        frames.Clear();assignments.Clear();intervals.Clear();displayIntervals.Clear();assignmentToCallback.Clear();
        windowStart=Now;previousCpu=ProcessUsage().Cpu;
    }
    public void Record(WorldFrameOutput frame,double assignmentMilliseconds)
    {
        var now=Now;
        if(frames.Count<1024){frames.Add(frame);assignments.Add(assignmentMilliseconds);}
        if(lastAssignment>0 && intervals.Count<1024)intervals.Add((now-lastAssignment)*1000);
        lastAssignment=now;awaitingCallback=now;
    }
    private void DisplayTick()
    {
        if(!active)return;
        var now=Now;
        if(lastCallback>0 && displayIntervals.Count<2048)displayIntervals.Add((now-lastCallback)*1000);
        lastCallback=now;
        if(awaitingCallback is {} assigned)
        {if(assignmentToCallback.Count<1024)assignmentToCallback.Add((now-assigned)*1000);awaitingCallback=null;}
    }
    // Darwin64 layout verified against the installed iOS SDK's sys/resource.h.
    [StructLayout(LayoutKind.Explicit,Size=144)]
    private struct ResourceUsage
    {
        [FieldOffset(0)] public long UserSeconds;
        [FieldOffset(8)] public int UserMicroseconds;
        [FieldOffset(16)] public long SystemSeconds;
        [FieldOffset(24)] public int SystemMicroseconds;
    }
    [DllImport(ObjCRuntime.Constants.SystemLibrary,EntryPoint="getrusage")]
    private static extern int GetResourceUsage(int who,out ResourceUsage usage);
    [StructLayout(LayoutKind.Explicit,Size=48)]
    private struct TaskBasicInfo
    {
        [FieldOffset(8)] public ulong ResidentBytes;
    }
    [DllImport(ObjCRuntime.Constants.SystemLibrary,EntryPoint="task_info")]
    private static extern int GetTaskInfo(uint task,int flavor,out TaskBasicInfo info,ref uint count);
    private static (long? WorkingSet,double? Cpu) ProcessUsage()
    {
        var cpu=GetResourceUsage(0,out var usage)==0
            ?(usage.UserSeconds+usage.SystemSeconds)*1000+(usage.UserMicroseconds+usage.SystemMicroseconds)/1000.0:(double?)null;
        long? workingSet=null;
        var library=ObjCRuntime.Dlfcn.dlopen(ObjCRuntime.Constants.SystemLibrary,1);
        if(library!=IntPtr.Zero)
        {
            try
            {
                var task=ObjCRuntime.Dlfcn.GetUInt32(library,"mach_task_self_");uint count=12;
                if(task!=0 && GetTaskInfo(task,20,out var info,ref count)==0 && count>=12 && info.ResidentBytes<=long.MaxValue)
                    workingSet=(long)info.ResidentBytes;
            }
            finally{ObjCRuntime.Dlfcn.dlclose(library);}
        }
        return (workingSet,cpu);
    }
    private static FrameProfileDistribution Distribution(IEnumerable<double> source)
    {
        var values=source.Order().ToArray();
        return new(values.Length,values.Length==0?null:values[(values.Length-1)/2],
            values.Length==0?null:values[(int)Math.Ceiling(values.Length*.95)-1]);
    }
    public void Flush(WorldRenderCoordinator coordinator,bool force=false)
    {
        var now=Now;var elapsed=now-windowStart;
        if((!force && elapsed<10) || frames.Count==0)return;
        var usage=ProcessUsage();
        var cpu=usage.Cpu is {} current && previousCpu is {} previous?(current-previous)/(elapsed*10):(double?)null;
#if MACCATALYST
        const string platform="MACCATALYST";
#else
        var platform=ObjCRuntime.Runtime.Arch.ToString();
#endif
        var report=new NativeFrameProfileReport(scenario,window++,lifecycleResets,elapsed,platform,
            UIDevice.CurrentDevice.Model,UIDevice.CurrentDevice.SystemVersion,
            NSProcessInfo.ProcessInfo.ThermalState.ToString(),NSProcessInfo.ProcessInfo.LowPowerModeEnabled,
            usage.WorkingSet,cpu,GC.GetTotalMemory(false),
            new(coordinator.Requests,coordinator.ReplacedRequests,coordinator.PoolDrops,coordinator.DiscardedFrames,coordinator.PresentedFrames),
            Distribution(frames.Select(f=>f.RenderMilliseconds)),Distribution(assignments),Distribution(intervals),
            Distribution(displayIntervals),Distribution(assignmentToCallback),frames.Average(f=>f.AllocatedBytes),
            new Dictionary<string,FrameProfileDistribution>
            {
                ["frameSetup"]=Distribution(frames.Select(f=>f.Timings!.Value.FrameSetupMilliseconds)),
                ["sceneSetup"]=Distribution(frames.Select(f=>f.Timings!.Value.SceneSetupMilliseconds)),
                ["terrain"]=Distribution(frames.Select(f=>f.Timings!.Value.TerrainMilliseconds)),
                ["scenePreparation"]=Distribution(frames.Select(f=>f.Timings!.Value.ScenePreparationMilliseconds)),
                ["world"]=Distribution(frames.Select(f=>f.Timings!.Value.WorldMilliseconds)),
                ["feedback"]=Distribution(frames.Select(f=>f.Timings!.Value.FeedbackMilliseconds)),
                ["lighting"]=Distribution(frames.Select(f=>f.Timings!.Value.LightingMilliseconds))
            },"Synthetic preview; first window includes warmup. Callback/assignment times do not establish display completion or energy. Unsupported process counters are null.");
        var json=JsonSerializer.Serialize(report,FrameProfileJsonContext.Default.NativeFrameProfileReport);
        File.AppendAllText(path,json+Environment.NewLine);Console.WriteLine("FRAME_PROFILE "+json);
        previousCpu=usage.Cpu;windowStart=now;
        frames.Clear();assignments.Clear();intervals.Clear();displayIntervals.Clear();assignmentToCallback.Clear();
    }
    public void Dispose(){resignObserver.Dispose();activeObserver.Dispose();displayLink.Invalidate();displayLink.Dispose();}
}
internal sealed record FrameProfileDistribution(int Samples,double? MedianMs,double? P95Ms);
internal sealed record FrameProfileQueues(long Requests,long ReplacedRequests,long PoolDrops,long DiscardedFrames,long PresentedFrames);
internal sealed record NativeFrameProfileReport(string Scenario,int Window,int LifecycleResets,double Seconds,string Environment,string Model,string Os,
    string ThermalState,bool LowPowerMode,long? ProcessWorkingSetBytes,double? ProcessCpuPercentOfOneCore,long ManagedBytes,
    FrameProfileQueues QueueTotals,FrameProfileDistribution Render,FrameProfileDistribution ImageAssignment,
    FrameProfileDistribution AssignmentInterval,FrameProfileDistribution DisplayCallbackInterval,
    FrameProfileDistribution AssignmentToNextDisplayCallback,double RenderBytesPerFrame,
    Dictionary<string,FrameProfileDistribution> Stages,string Limits);
[JsonSourceGenerationOptions(PropertyNamingPolicy=JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(NativeFrameProfileReport))]
internal partial class FrameProfileJsonContext : JsonSerializerContext {}
#endif

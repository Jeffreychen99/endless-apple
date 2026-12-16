#if DEBUG || FRAME_PROFILE
using CoreAnimation;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Endless.Apple.iOS;

/// <summary>Opt-in bounded decode/fill/display-opportunity timings; never claims physical scanout.</summary>
internal sealed class VitalsPresentationProfiler:IDisposable
{
    private readonly CADisplayLink display;
    private readonly NSObject suspended,resumed;
    private bool active=true,failed;
    private readonly List<(long Received,long Decoded,long Filled)> pending=[];
    private readonly string path;
    private long? received,decoded;
    private int samples;
    internal int CompletedSamples=>samples;
    internal VitalsPresentationProfiler()
    {
        var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HudProfiles");
        Directory.CreateDirectory(directory);path=Path.Combine(directory,$"vitals-{Guid.NewGuid():N}.jsonl");
        display=CADisplayLink.Create(DisplayTick);display.Paused=true;display.AddToRunLoop(NSRunLoop.Main,NSRunLoopMode.Common);
        suspended=UIApplication.Notifications.ObserveWillResignActive((_,_)=>SetActive(false));
        resumed=UIApplication.Notifications.ObserveDidBecomeActive((_,_)=>SetActive(true));
        Console.WriteLine("HUD_PROFILE_PATH "+path);
    }
    private void SetActive(bool value){active=value;received=decoded=null;pending.Clear();display.Paused=true;}
    internal void FrameReceived()=>received=active && !failed?Stopwatch.GetTimestamp():null;
    internal void PacketDecoded(byte action,byte family,int length)=>decoded=active && !failed?Stopwatch.GetTimestamp():null;
    internal void Presented(bool changed,WorldPipelineSample? packet=null)
    {
        var receipt=packet?.Received??received;var decode=packet?.Decoded??decoded;received=decoded=null;
        if(!active || failed || !changed || decode is null || samples+pending.Count>=128)return;
        pending.Add((receipt??decode.Value,decode.Value,Stopwatch.GetTimestamp()));display.Paused=false;
    }
    private void DisplayTick()
    {
        var now=Stopwatch.GetTimestamp();
        foreach(var value in pending)
        {
            var report=new VitalsTimingSample(++samples,Milliseconds(value.Decoded,value.Filled),Milliseconds(value.Filled,now),Milliseconds(value.Decoded,now),Milliseconds(value.Received,value.Decoded),Milliseconds(value.Received,value.Filled),Milliseconds(value.Received,now));
            try{File.AppendAllText(path,JsonSerializer.Serialize(report,VitalsTimingJson.Default.VitalsTimingSample)+"\n");}
            catch(Exception error)when(error is IOException or UnauthorizedAccessException){failed=true;break;}
        }
        pending.Clear();display.Paused=true;
    }
    private static double Milliseconds(long start,long end)=>(end-start)*1000.0/Stopwatch.Frequency;
    public void Dispose(){display.Invalidate();display.Dispose();suspended.Dispose();resumed.Dispose();pending.Clear();}
}
internal sealed record VitalsTimingSample(int Sample,double DecodeToFillMs,double FillToDisplayCallbackMs,double DecodeToDisplayCallbackMs,double ReceiveToDecodeMs,double ReceiveToFillMs,double ReceiveToDisplayCallbackMs);
[JsonSourceGenerationOptions(PropertyNamingPolicy=JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(VitalsTimingSample))]
internal partial class VitalsTimingJson:JsonSerializerContext {}
#endif

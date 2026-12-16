namespace Endless.Apple.Protocol;

public readonly record struct WorldPipelineSample(long Id,long Received,long DecodeStarted,long Decoded,
    long? Applied=null,long? Processed=null,long? Vitals=null,long? Panels=null,long? Frame=null);
public sealed record WorldPipelineReport(long TimestampFrequency,WorldPipelineSample[] Samples,
    long NativePresentations,long NativePresentationTicks,long MaxNativePresentationTicks);

/// <summary>Opt-in, bounded monotonic stage stamps. Contains no packet content or account identity.</summary>
public sealed class WorldPipelineTimings(TimeProvider? clock=null)
{
    private enum Stage { Processed,Vitals,Panels,Frame,Applied }
    private readonly TimeProvider clock=clock??TimeProvider.System;
    private readonly object gate=new();
    private readonly WorldPipelineSample[] samples=new WorldPipelineSample[128];
    private long received,decodeStarted,serial,nativeCount,nativeTicks,nativeMax;
    // The sole frame reader may complete off the UI thread. Other stages use sample IDs.
    public void FrameReceived()=>Interlocked.Exchange(ref received,this.clock.GetTimestamp());
    public void DecodeStarted()=>decodeStarted=this.clock.GetTimestamp();
    public long Decoded()
    {
        lock(gate)
        {
            var id=++serial;var now=this.clock.GetTimestamp();
            samples[id%samples.Length]=new(id,Interlocked.Exchange(ref received,0),decodeStarted,now);
            return id;
        }
    }
    public long Latest {get{lock(gate)return serial;}}
    public WorldPipelineSample? LatestSample {get{lock(gate)return serial==0?null:samples[serial%samples.Length];}}
    public void Applied(long id)=>Stamp(id,Stage.Applied);
    public void Processed(long id)=>Stamp(id,Stage.Processed);
    public void VitalsUpdated(long id)=>Stamp(id,Stage.Vitals);
    public void PanelsUpdated(long id)=>Stamp(id,Stage.Panels);
    public void FramePresented(long id)=>Stamp(id,Stage.Frame);
    private void Stamp(long id,Stage stage)
    {
        if(id<=0)return;
        lock(gate)
        {
            ref var sample=ref samples[id%samples.Length];if(sample.Id!=id)return;
            var now=this.clock.GetTimestamp();
            sample=stage switch
            {
                Stage.Processed=>sample with {Processed=sample.Processed??now},
                Stage.Vitals=>sample with {Vitals=sample.Vitals??now},
                Stage.Panels=>sample with {Panels=sample.Panels??now},
                Stage.Frame=>sample with {Frame=sample.Frame??now},
                _=>sample with {Applied=sample.Applied??now}
            };
        }
    }
    public long NativePresentationStarted()=>this.clock.GetTimestamp();
    public void NativePresentationFinished(long start)
    {
        var elapsed=this.clock.GetTimestamp()-start;
        lock(gate){nativeCount++;nativeTicks+=elapsed;nativeMax=Math.Max(nativeMax,elapsed);}
    }
    public WorldPipelineReport Snapshot()
    {
        lock(gate)return new(this.clock.TimestampFrequency,samples.Where(s=>s.Id>0).OrderBy(s=>s.Id).ToArray(),nativeCount,nativeTicks,nativeMax);
    }
}

using Endless.Apple.iOS;
using Endless.Apple.Protocol;

internal static class DisplayPipelineTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception("Display pipeline: "+why);checks++;}
        var latest=0;var seen=0;var refreshes=0;
        using var queue=new DisplayRefreshQueue(()=>{seen=latest;refreshes++;});
        for(var i=1;i<=100;i++){latest=i;queue.Request();}
        Check(refreshes==0 && queue.Requests==100,"packet burst does not refresh synchronously");
        queue.Flush();Check(refreshes==1 && seen==100 && !queue.Pending,"one display callback publishes latest state");
        queue.Flush();Check(refreshes==1,"idle callback does no work");
        DisplayRefreshQueue? reentrant=null;var again=0;
        using(reentrant=new(()=>{if(++again==1)reentrant!.Request();}))
        {reentrant.Request();reentrant.Flush();Check(reentrant.Pending,"refresh can invalidate itself without losing work");reentrant.Flush();Check(again==2 && !reentrant.Pending,"reentrant work waits for next display");}
        queue.Request();queue.Dispose();queue.Flush();queue.Request();Check(refreshes==1 && !queue.Pending,"teardown cancels queued view work");
        var clock=new ManualTimeProvider();var timings=new WorldPipelineTimings(clock);
        void Advance(int milliseconds)=>clock.AdvanceTo(clock.GetTimestamp()+milliseconds);
        Advance(1);timings.FrameReceived();Advance(2);timings.DecodeStarted();Advance(3);var id=timings.Decoded();timings.Applied(id);
        Advance(4);timings.VitalsUpdated(id);Advance(5);timings.Processed(id);
        Advance(6);timings.PanelsUpdated(id);Advance(7);timings.FramePresented(id);
        var sample=timings.Snapshot().Samples.Single();
        Check(sample.Received==1 && sample.DecodeStarted==3 && sample.Decoded==6,"receipt/queue/decode stages use monotonic clock");
        Check(sample.Applied==6 && sample.Vitals==10 && sample.Processed==15 && sample.Panels==21 && sample.Frame==28,"immediate and deferred stamps remain distinct");
        timings.FramePresented(id);Check(timings.Snapshot().Samples.Single().Frame==28,"animation cannot overwrite first presentation");
        var held=timings.Snapshot();
        for(var i=0;i<200;i++){timings.FrameReceived();timings.DecodeStarted();timings.Decoded();}
        timings.PanelsUpdated(id);
        Check(timings.Snapshot().Samples.Length==128 && held.Samples.Single()==sample,"bounded ring preserves published report and ignores overwritten IDs");
        var start=timings.NativePresentationStarted();Advance(3);timings.NativePresentationFinished(start);
        Check(timings.Snapshot().NativePresentationTicks==3 && timings.Snapshot().NativePresentations==1,"native presentation duration kept separately");
        var receipts=0;byte[] body=[5,7,1,2];
        using var stream=new MemoryStream(EoWire.Frame(body));
        Check((await EoWire.ReadFrameAsync(stream,default,()=>receipts++)).SequenceEqual(body) && receipts==1,"one receipt after complete frame assembly");
        try{await EoWire.ReadFrameAsync(new MemoryStream([5,254,1]),default,()=>receipts++);throw new Exception("EOF accepted");}
        catch(EndOfStreamException){Check(receipts==1,"truncated frame produces no successful receipt");}
        Console.WriteLine("Display burst: 100 refresh requests -> 1 flush; idle/reentrant/disposal and bounded timing checks passed.");
        return checks;
    }
}

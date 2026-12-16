using Endless.Apple.Protocol;

internal static class WorldWriteDeadlineTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Write deadline: "+why);checks++;}
        foreach(var scenario in new[]{"complete","blocked","canceled"})
        {
            var clock=new ManualTimeProvider();var traffic=new WorldTrafficMeter{Enabled=true};using var source=new Sink(scenario=="complete");using var stream=new WorldWriteDeadlineStream(source,clock,traffic);using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var write=stream.WriteAsync(new byte[]{1,2},stop.Token).AsTask();
            if(scenario=="complete")
            {
                await write;Check(source.Writes==1 && !source.Closed,"fast writes do not close the owned connection");
                Check(traffic.Totals==(0,2),"completed write counted");
                traffic.Enabled=false;await stream.WriteAsync(new byte[3]);Check(traffic.Totals==(0,2),"disabled overlay stops counting");
                continue;
            }
            await clock.WaitForTimerDueAsync(5000,stop.Token);
            if(scenario=="canceled")stop.Cancel();else clock.AdvanceTo(5000);
            try{await write;throw new Exception("Blocked write was reported complete.");}
            catch(IOException error)when(scenario=="blocked"){Check(error.InnerException is TimeoutException && source.Closed,"timeout closes the uncertain transport");}
            catch(OperationCanceledException)when(scenario=="canceled"){checks++;}
            Check(source.Writes==1 && traffic.Totals==(0,0),"failed write neither counted nor retried");
        }
        // Exercise the actual movement writer: no movement acknowledgement
        // deadline can start while this underlying write is blocked.
        var timer=new ManualTimeProvider();using var peer=new MovePeer();using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        var world=new RechargedWorldState(42,timeProvider:timer){TrafficMeter=new(){Enabled=true}};var queued=false;
        var running=world.RunAsync(peer,session,new(1,21,0,0,164){SessionId=42},w=>{if(w.Entered && !queued){queued=true;Check(w.RequestMove(3),"valid movement queued");}},cancel.Token,canWalk:(_,_)=>true);
        await peer.Blocked.Task.WaitAsync(cancel.Token);Check(world.MovePending && world.Player!.X==0,"blocked write reserves one tile but does not predict confirmed position");
        await timer.WaitForTimerDueAsync(5000,cancel.Token);timer.AdvanceTo(5000);
        try{await running;throw new Exception("Blocked movement remained playable.");}
        catch(IOException error){Check(error.InnerException is TimeoutException,"actual movement exits through the bounded write failure");}
        Check(peer.Closed && peer.MoveWrites==1 && !world.Entered && !world.MovePending && !world.RequestMove(3),"ended transport clears readiness and cannot queue an unattended move");
        Check(world.TrafficMeter.Totals==(peer.IncomingBytes,peer.CompletedWriteBytes),"real session counts full frames, including headers, across fragmented reads");
        return checks;
    }
    private class Sink(bool immediate):Stream
    {
        public int Writes;public bool Closed;
        private readonly TaskCompletionSource pending=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default){Writes++;return immediate?ValueTask.CompletedTask:new(pending.Task);}
        protected override void Dispose(bool disposing){Closed=true;if(!immediate)pending.TrySetException(new IOException("Synthetic closed transport."));base.Dispose(disposing);}
        public override bool CanRead=>true;public override bool CanWrite=>!Closed;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
    private sealed class MovePeer:Sink
    {
        private readonly MemoryStream input;
        public long IncomingBytes=>input.Length;
        public long CompletedWriteBytes;
        public int MoveWrites;
        public readonly TaskCompletionSource Blocked=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public MovePeer():base(false)
        {
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
            byte[] appearance=[13,224,.."Preview"u8.ToArray(),255,..actor,255];byte[] entered=[5,30,3,4,1,254,254,1,254,254,1,255];
            input=new([..EoWire.Frame(RechargedSession.Transform(appearance,6,true)),..EoWire.Frame(RechargedSession.Transform(entered,6,true))]);
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default)
        {var body=RechargedSession.Transform(data.Span[2..],9,false);if(body[0]!=21 || body[1]!=206){Writes++;CompletedWriteBytes+=data.Length;return ValueTask.CompletedTask;}MoveWrites++;Blocked.TrySetResult();return base.WriteAsync(data,token);}
        public override async ValueTask<int> ReadAsync(Memory<byte> data,CancellationToken token=default)
        {if(input.Position<input.Length)return await input.ReadAsync(data[..1],token);await Task.Delay(Timeout.Infinite,token);return 0;}
    }
}

using Endless.Apple.Protocol;
using System.Threading.Channels;

internal static class HeldMovementTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var scenario in new[]{"deadline","release","reply-window","blocked","replan"})
        {
            void Check(bool ok,string why){if(!ok)throw new Exception($"Held movement {scenario}: {why}");checks++;}
            var replan=scenario=="replan";
            var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=!replan};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var signals=Enumerable.Range(0,4).Select(_=>new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
            var walks=0;var started=false;var blocked=false;
            void Receive(byte[] body,int key)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            void Ack(int x)=>Receive([2,31,..EoWire.Number(x,1),..EoWire.Number(0,1),1],20);
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255],6);Receive([5,7,3,4,1,254,254,1,254,254,1,255],6);
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);var walk=RechargedIdentifiers.Outgoing(21,206);
                if((body[0],body[1])!=(walk.Action,walk.Family))return;
                walks++;Check(walks<=3,"bounded sampled intent cannot create an autonomous repeat loop");
                if(walks==2)Check(clock.GetTimestamp()==1361,"successor sends at360ms, without a later display sample");
                if(walks==3)Check(scenario=="reply-window" && clock.GetTimestamp()==1721,"reply unlock starts retained step immediately without new input");
                if(scenario!="reply-window")Ack(walks);
                signals[walks-1].TrySetResult();
            };
            var run=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || started)return;started=true;clock.AdvanceTo(1000);
                Check(replan?w.RequestMoveWithReadyTick(3):w.RequestMove(3),"initial walking input accepted");
                // Reproduce a1ms writer offset after the display sampled input.
                clock.AdvanceTo(1001);
            },stop.Token,(_,_)=>!blocked,tick:w=>
            {
                if(replan && clock.GetTimestamp()==1361)ready.TrySetResult();
            },canPredictMovement:(_,_)=>true);
            try
            {
                await signals[0].Task.WaitAsync(stop.Token);
                if(replan)
                {
                    clock.AdvanceTo(1330);
                    await clock.WaitForTimerDueAsync(1361,stop.Token);
                    clock.AdvanceTo(1360);
                    Check(!world.CanRequestMovement && walks==1,"no early step");
                    clock.AdvanceTo(1361);
                    await ready.Task.WaitAsync(stop.Token);
                    await clock.WaitForTimerDueAsync(1461,stop.Token);
                    Check(walks==1,"ready tick returns to normal cadence without repeating input");
                    continue;
                }
                world.MaintainHeldMovement(3);
                await clock.WaitForTimerDueAsync(1361,stop.Token);
                if(scenario=="release")world.ReleaseManualMovement();
                if(scenario=="blocked")blocked=true;
                clock.AdvanceTo(1360);Check(walks==1,"no early packet is sent");clock.AdvanceTo(1361);
                if(scenario is "deadline" or "reply-window")
                {
                    await signals[1].Task.WaitAsync(stop.Token);
                    if(scenario=="reply-window")
                    {
                        world.MaintainHeldMovement(3);clock.AdvanceTo(1721);
                        Check(walks==2 && world.UnconfirmedMovementCount==2,"full prediction window does not send a third unconfirmed step");
                        Ack(1);await signals[2].Task.WaitAsync(stop.Token);
                    }
                }
                world.ReleaseManualMovement();clock.AdvanceTo(2200);
                // Observe a later packet round so pending owner work has a turn.
                Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255],20);
                await Task.Delay(20,stop.Token);
                Check(walks==(scenario=="reply-window"?3:scenario=="deadline"?2:1),"release/blocking prevents unsent continuation and no sample means no further repeat");
            }
            finally{stop.Cancel();try{await run;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}}
        }
        return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> incoming=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)incoming.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> data,CancellationToken token=default){var b=await incoming.Reader.ReadAsync(token);data.Span[0]=b;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}

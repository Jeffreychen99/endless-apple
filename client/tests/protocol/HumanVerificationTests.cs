using Endless.Apple.Protocol;
using System.Threading.Channels;

internal static class HumanVerificationTests
{
    // Independent synthetic vectors: lower-case payload -> uppercase submitted
    // text, initial nested encoding and replacement single encoding.
    private static readonly byte[] Initial=[36,99,6,254,8,254,72,63,62,83,62,84,63,69,66,77,67,63,67,71,67,81,68,65,68,76,68,82,69,71,69,76,70,66];
    private static readonly byte[] Replacement=[22,99,20,254,68,67,70,63,71,82,62,75,64,71];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Verification: "+why);checks++;}
        var isolated=new RechargedWorldState(42);
        foreach(var packet in new byte[][]{[36,98,..Initial[2..]],[35,99,..Initial[2..]],[37,98,1,1]})
            Check(!isolated.Apply(packet) && !isolated.HumanVerificationRequired,"unrelated messages cannot change verification");
        foreach(var packet in new byte[][]{[36,99],Initial[..^1],[22,99]})
        {
            try{isolated.Apply(packet);throw new Exception("Truncated challenge was ignored.");}
            catch(WorldVerificationException){checks++;}
        }
        Check(isolated.Apply(Initial) && isolated.HumanVerificationRequired,"nested challenge is recognized");
        var revision=isolated.HumanVerificationRevision;
        Check(isolated.Apply(Initial) && isolated.HumanVerificationRevision==revision,"duplicate challenge cannot reset its deadline or resend");
        Check(!isolated.Apply([37,98,1,1]) && isolated.HumanVerificationRequired,"unrelated-family close cannot unlock input");
        Check(isolated.Apply([37,99]) && !isolated.HumanVerificationRequired,"explicit server acknowledgement releases verification");
        foreach(var scenario in new[]{"accepted","extended-ack","opaque-ack","duplicate","replacement","timeout"})
        {
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var state=new RechargedWorldState(42,timeProvider:clock);
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            void Receive(byte[] body,int key)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            void Challenge(byte[] normalized)=>Receive([normalized[0]==36?(byte)31:(byte)19,81,..normalized[2..]],20);
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255],6);
            Receive([5,7,3,4,1,254,254,1,254,254,1,255],6);
            var phase=0;var walks=0;var answers=0;
            peer.Written=bytes=>{
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
                if(body[0]==3 && body[1]==81)
                {
                    answers++;
                    Check(state.HumanVerificationRequired && walks==0,"writing a response never unlocks movement");
                    var replacement=answers==2;
                    Check(body.AsSpan(3).SequenceEqual(replacement?new byte[]{62,254,70,71,72,73,74}:new byte[]{55,254,65,66,67,68,69}),"exact current wire answer and player-bound context");
                    Check(answers<=(scenario=="replacement"?2:1),"at most one response per received challenge");
                    if(scenario=="timeout"){clock.AdvanceTo(12000);return;}
                    if(scenario=="replacement" && answers==1){Challenge(Replacement);return;}
                    if(scenario=="duplicate")Challenge(Initial);
                    Receive(scenario=="extended-ack"?new byte[]{32,81,1}:scenario=="opaque-ack"?new byte[]{32,81,1,2}:new byte[]{32,81},20);return;
                }
                if(body[0]!=18 || body[1]!=31)return;
                walks++;Check(phase==3,"pre-challenge movement was discarded");
                Receive([2,31,2,1,1],20);
            };
            void Changed(RechargedWorldState w)
            {
                if(!w.Entered)return;
                if(phase==0)
                {
                    phase=1;Check(w.CanRequestMovement && w.RequestMove(3),"fixture starts ready and queues an ordinary move");
                    // Insert the same event before the writer gets the queued
                    // move; the network duplicate then exercises actual dispatch.
                    w.Apply(Initial);
                    Check(w.HumanVerificationRequired && !w.RequestMove(3) && !w.RequestAttack() && !w.CanRepeatAttack && !w.RequestSit(true),"pending verification gates all gameplay input");
                    Challenge(Initial);phase=2;
                }
                else if(phase==2 && !w.HumanVerificationRequired)
                {phase=3;Check(w.RequestMove(3),"only server confirmation permits a fresh move");}
                else if(phase==3 && w.Player?.X==1)
                {Check(walks==1,"one fresh server-confirmed move resumes");stop.Cancel();}
            }
            try
            {
                await state.RunAsync(peer,session,new(1,21,0,0,164){SessionId=42},Changed,stop.Token,(_,_)=>true);
                throw new Exception("Fixture ended unexpectedly.");
            }
            catch(WorldVerificationException) when(scenario=="timeout")
            {Check(walks==0 && answers==1 && !state.Entered,"missing confirmation closes without retrying or moving");}
            catch(OperationCanceledException) when(stop.IsCancellationRequested && scenario!="timeout"){}
            Check(answers==(scenario=="replacement"?2:1),"initial/replacement responses are accounted exactly once");
            if(scenario!="timeout")Check(phase==3 && walks==1,"session completed the automatic response/confirmation cycle");
        }
        return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> incoming=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)incoming.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await incoming.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
    }
}

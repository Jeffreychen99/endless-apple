using Endless.Apple.Protocol;
using System.Threading.Channels;

internal static class QuestHistoryTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] Header(int page)=>[38,57,..N(page,1),1,1,1,1,1,1,1,1,255,255];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] packet=[..Header(2),..N(85,2),..N(7,2),..N(85,2),..N(64000,2)];
        var history=WorldQuestHistory.Parse(packet);
        Check(history.QuestIds.SequenceEqual(new[]{85,7,85,64000}),"history preserves IDs, duplicates and server order");
        Check(WorldQuestHistory.Parse(Header(2)).QuestIds.Count==0,"confirmed empty history");
        var state=new RechargedWorldState(42);Check(state.QuestHistory is null,"missing is not empty");
        byte[] active=[..Header(1),..N(85,2),..N(3,2),..N(0,1),.."Talk to Billy Broke."u8.ToArray(),255,..N(0,2),..N(0,2),..N(0,2),255];
        state.Apply(active);var journal=state.QuestJournal;state.Apply(packet);
        Check(ReferenceEquals(journal,state.QuestJournal) && state.QuestJournal?.QuestForNpc("Billy Broke")==85,"history must not replace active objective routing");
        var before=state.QuestHistory;
        foreach(var bad in new byte[][]{[38,57],[38,57,255],[38,57,0],packet[..^1],[..Header(2),1,1],[..Header(2),255,1],[..Header(2),0,1],[..Header(2),..new byte[4098]]})
        {state.Apply(bad);Check(ReferenceEquals(before,state.QuestHistory) && state.QuestHistoryStatus is not null,"invalid history atomic");Check(ReferenceEquals(journal,state.QuestJournal),"bad history changed active journal");}
        for(var i=0;i<13;i++)
        {try{WorldQuestHistory.Parse(packet.AsSpan(0,i));throw new Exception("truncated header accepted");}catch(InvalidDataException){checks++;}}
        state.Apply(Header(2));Check(state.QuestHistory?.QuestIds.Count==0 && ReferenceEquals(journal,state.QuestJournal),"empty history does not erase active objectives");
        foreach(var mode in new[]{"success","stale","replacement","timeout","malformed"})
        {
            var world=new RechargedWorldState(42);using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(mode=="timeout"?12:4));
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            void Receive(byte[] body,int key)
            {var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
            var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
            Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255],6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);
            world.Apply(active);var ownActive=world.QuestJournal;
            var requested=false;var sent=0;var done=false;
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[0]!=33 || body[1]!=78)return;
                if(body.Length==4 && body[3]==2)return; // Independent active-journal refresh.
                sent++;Check(body.Length==4 && body[3]==3,"history request must use page2 only");
                if(mode!="timeout")Receive(mode=="malformed"?packet[..^1]:packet.ToArray(),20);
            };
            try
            {
                await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
                {
                    if(!w.Entered || w.Player is null)return;
                    if(!requested)
                    {
                        requested=true;Check(w.RequestQuestHistory() && !w.RequestQuestHistory(),"bounded one pending history refresh");
                        if(mode is "stale" or "replacement")
                        {
                            w.Apply([3,216,..N(0,1)]);
                            if(mode=="replacement")
                            {w.Apply([22,216,..N(0,1)]);w.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Check(w.RequestQuestHistory(),"new scene refresh allowed");}
                        }
                        return;
                    }
                    if(w.QuestHistoryPending)return;
                    if(mode is "success" or "replacement" or "malformed")
                    {Check(sent==1,"one request without replay");Check(mode=="malformed"?w.QuestHistory is null && w.QuestHistoryStatus is not null:w.QuestHistory?.QuestIds.Count==4,"confirmed result or unavailable, never guessed empty");Check(ReferenceEquals(ownActive,w.QuestJournal),"history result changed active journal");done=true;stop.Cancel();}
                },stop.Token,tick:w=>
                {
                    if(requested && !w.QuestHistoryPending && mode is "timeout" or "stale")
                    {Check(sent==(mode=="timeout"?1:0) && w.QuestHistory is null && w.QuestHistoryStatus is not null,"bounded missing/stale result");done=true;stop.Cancel();}
                });
            }
            catch(OperationCanceledException)when(done){}
            Check(done,"history fixture completed");
        }
        return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}

using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;
internal static class DocumentItemTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static ItemDescriptor Item()=>ItemDescriptor.Parse([..N(2,2),1,1,1,1,1,1,1,1]);
    public static async Task<int> RunAsync(string? assets)
    {
        var checks=0;
        if(assets is not null)
        {
            var catalog=ItemCatalog.Load(assets);var pages=new ItemDocumentArtwork(assets);var ids=Enumerable.Range(1,catalog.Count).Where(id=>catalog.Find(id) is {Type:34,EffectTarget:>0}).ToArray();
            if(ids.Length==0)throw new Exception("No original document pages found");checks++;
            foreach(var id in ids)
            {var page=pages.Find(catalog.Find(id)!.EffectTarget);if(page is null || page.Width<50 || page.Height<50 || page.Rgba.Where((b,i)=>i%4==3).Any(a=>a!=255))throw new Exception("Original document artwork incomplete");checks++;if(!ReferenceEquals(page,pages.Find(catalog.Find(id)!.EffectTarget)))throw new Exception("Document page rebuilt unnecessarily");checks++;}
            if(pages.Find(64008) is not null || pages.Find(0) is not null)throw new Exception("Missing artwork fabricated");checks++;
        }
        foreach(var mode in new[]{"consumed","reusable","bag-first","duplicate","wrong-item","wrong-count","malformed","refused","stale-target","stale-stack","queued-transition","sent-transition","timeout","failed-write"})checks+=await Run(mode);
        return checks;
    }
    private static async Task<int> Run(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Document {mode}: {why}");checks++;}
        var target=2;var world=new RechargedWorldState(42,equipmentType:_=>34,itemEffectTarget:_=>target);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(14));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        byte[] Bag(int amount)=>[241,226,..N(20,2),..N(70,2),..Item().ToArray(),..N(amount,4)];
        var a=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(a,0);N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..a,255]);Send(Bag(3));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var writes=0;var done=false;var remaining=mode=="reusable"?3:mode=="wrong-count"?1:2;
        byte[] Ack()=>[2,100,..N(34,1),..Item().ToArray(),..N(remaining,4),..N(20,2)];
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[0]!=30 || body[1]!=13)return;
            writes++;Check(body.AsSpan(3).SequenceEqual(Item().ToArray()),"ordinary exact descriptor only");Check(world.LastDocumentRead is null && world.Inventory!.Entries[0].Amount==3,"no optimistic read result or consumption");
            if(mode=="failed-write")throw new IOException("Synthetic interrupted write");
            if(mode=="timeout")return;
            if(mode=="refused"){Send([31,100,..N(0,1)]);return;}
            if(mode=="sent-transition"){Send([3,216,..N(0,1)]);return;}
            if(mode=="bag-first")Send(Bag(remaining));
            if(mode=="wrong-item"){var other=Ack();N(3,2).CopyTo(other,3);world.Apply(other);Check(world.ItemUsePending && world.LastDocumentRead is null,"unrelated result cannot open document");}
            var ack=Ack();Send(mode=="malformed"?ack[..^1]:ack);if(mode=="duplicate")Send(Ack());
        };
        void Finish()
        {
            if(done || stage!=1 || world.ItemUsePending)return;
            var stale=mode.StartsWith("stale-") || mode=="queued-transition";Check(writes==(stale?0:1),"no stale dispatch or replay");
            if(mode is "consumed" or "reusable" or "bag-first" or "duplicate" or "wrong-item")
            {Check(!world.InventoryUnsupported && world.Inventory!.Entries[0].Amount==remaining && world.LastDocumentRead is {Graphic:2,Revision:1} && world.ItemUseStatus=="Document read.","confirmed absolute count and catalog page");var read=world.LastDocumentRead;world.Apply(Ack());Check(ReferenceEquals(read,world.LastDocumentRead),"late duplicate never reopens or consumes");}
            else if(stale || mode=="refused")Check(!world.InventoryUnsupported && world.LastDocumentRead is null,"unsent or refused document never opens");
            else Check(world.InventoryUnsupported && world.LastDocumentRead is null,"unsupported result never opens document or guesses inventory");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || done)return;
                if(stage==0)
                {stage=1;Check(w.RequestUse(Item()),"document explicitly requested");Check(!w.RequestUse(Item()),"one in-flight use");if(mode=="stale-target")target=3;if(mode=="stale-stack")w.Apply(Bag(4));if(mode=="queued-transition")w.Apply([3,216,..N(0,1)]);Finish();return;}
                Finish();
            },stop.Token,tick:_=>Finish());
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(mode=="failed-write"){Check(writes==1 && world.InventoryUnsupported && world.LastDocumentRead is null,"interrupted read never replays or opens");done=true;}
        Check(done,"fixture finished");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}

using Endless.Apple.Protocol;
using System.Threading.Channels;
internal static class TextItemTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static ItemDescriptor Item(int variant=0)=>ItemDescriptor.Parse([..N(2,2),..N(variant,1),1,1,1,1,1,1,1]);
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        Check(WorldTextItem.Validate("Abc") is not null && WorldTextItem.Validate("abcdefghijklM") is not null && WorldTextItem.Validate("    ") is not null,"bounded input");
        foreach(var bad in new[]{"Test\nName","Test\u00ff","Testé","Test\0"})Check(WorldTextItem.Validate(bad) is not null,"unsafe text rejected");
        Check(WorldTextItem.Validate("Test Title!") is null && WorldTextItem.Validate("Abcd") is null,"desktop filter and length");
        byte[] ack=[2,100,..N(33,1),..Item().ToArray(),..N(2,4),..N(19,2),..N(1,1)];
        for(var i=0;i<ack.Length;i++){try{WorldItemUse.Parse(ack.AsSpan(0,i));throw new Exception("Truncated text-item reply accepted");}catch(InvalidDataException){checks++;}}
        foreach(var effect in new[]{0,3,252}){var bad=ack.ToArray();bad[^1]=N(effect,1)[0];try{WorldItemUse.Parse(bad);throw new Exception("Unknown text effect accepted");}catch(InvalidDataException){checks++;}}
        foreach(var reason in new[]{0,1,2,3,4,5,7,8})
        {
            byte[] refusal=[31,100,..N(reason,1),..(reason>=7?N(2,2):Array.Empty<byte>()),..(reason==8?N(10,3):Array.Empty<byte>())];
            Check(WorldItemRefusal.Parse(refusal).Reason==reason,"current item refusal decoded");
            for(var i=0;i<refusal.Length;i++){try{WorldItemRefusal.Parse(refusal.AsSpan(0,i));throw new Exception("Truncated refusal accepted");}catch(InvalidDataException){checks++;}}
        }
        foreach(var bad in new byte[][]{[31,100,255],[31,100,..N(6,1)],[31,100,..N(9,1)],[31,100,..N(7,1),255,1]})
        {try{WorldItemRefusal.Parse(bad);throw new Exception("Malformed refusal accepted");}catch(InvalidDataException){checks++;}}
        foreach(var effect in new[]{1,2})
        foreach(var mode in new[]{"normal","malformed","wrong-effect","wrong-count","refused","timeout","stale-stack","stale-effect","transition","refusal-1","refusal-2","refusal-3","refusal-4","refusal-5","refusal-7","refusal-8"})checks+=await Run(mode,effect);
        return checks;
    }
    private static async Task<int> Run(string mode,int effect)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Text item {effect}/{mode}: {why}");checks++;}
        var clock=mode=="timeout"?new ManualTimeProvider():null;
        var target=effect;var world=new RechargedWorldState(42,timeProvider:clock,equipmentType:id=>id==2?33:0,itemEffectTarget:_=>target);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        byte[] Bag(int amount)=>[241,226,..N(20,2),..N(70,2),..Item().ToArray(),..N(amount,4)];
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Bag(3));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var done=false;var sent=0;var refreshes=0;
        byte[] Ack()=>[2,100,..N(33,1),..Item().ToArray(),..N(mode=="wrong-count"?1:2,4),..N(19,2),..N(mode=="wrong-effect"?3-effect:effect,1)];
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]==1 && body[1]==52){refreshes++;return;}
            if(body[0]!=30 || body[1]!=13)return;
            sent++;Check(body.AsSpan(3).SequenceEqual([..Item().ToArray(),.."Test Title"u8.ToArray()]),"exact current descriptor plus raw text, no delimiter");
            Check(world.Inventory!.Entries[0].Amount==3 && world.ItemUsePending,"no optimistic consumption");
            Check(!world.RequestTextItem(Item(),"Other Name") && !world.RequestUse(Item()) && !world.RequestDrop(Item(),1),"pending isolation");
            if(mode=="timeout"){clock!.AdvanceTo(11000);return;}
            if(mode.StartsWith("refusal-"))
            {
                var reason=int.Parse(mode[8..]);Send([31,100,..N(reason,1),..(reason>=7?N(2,2):Array.Empty<byte>()),..(reason==8?N(10,3):Array.Empty<byte>())]);return;
            }
            if(mode=="refused"){Send([31,100,..N(0,1)]);return;}
            if(mode=="transition"){Send([3,216,..N(0,1)]);return;}
            var reply=Ack();Send(mode=="malformed"?reply[..^1]:reply);
        };
        void Finish()
        {
            if(!requested || world.ItemUsePending)return;
            var stale=mode.StartsWith("stale-");Check(sent==(stale?0:1),"one send and no replay");
            if(mode=="normal")
            {Check(world.ItemUseStatus==(effect==1?"Title changed.":"Message delivered.") && world.Inventory!.Entries[0].Amount==2 && !world.InventoryUnsupported,"confirmed effect and bag");}
            else if(stale || mode=="refused" || mode.StartsWith("refusal-"))Check(!world.InventoryUnsupported && world.Inventory!.Entries[0].Amount==(mode=="stale-stack"?4:3),"unsent/refused input retains inventory");
            else Check(world.InventoryUnsupported && world.ItemUseStatus!.Contains("unconfirmed"),"ambiguous result not success");
            var amount=world.Inventory!.Entries[0].Amount;world.Apply(Ack());Check(world.Inventory!.Entries[0].Amount==amount,"duplicate cannot consume twice");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(!requested)
                {
                    Check(w.CanChooseTextItem(Item()) && !w.RequestUse(Item()),"text choice required");
                    Check(!w.RequestTextItem(Item(),"a") && !w.RequestTextItem(Item(),"bad\ntext") && !w.RequestTextItem(Item(1),"Test Title"),"invalid/stale choices rejected");
                    requested=true;Check(w.RequestTextItem(Item(),"Test Title"),"explicit input queued");
                    if(mode=="stale-stack")w.Apply(Bag(4));if(mode=="stale-effect")target=3;return;
                }
                Finish();
            },stop.Token,tick:_=>Finish());
        }
        catch(OperationCanceledException)when(done){}
        Check(done,"fixture finished");Check(refreshes==(mode=="normal" && effect==1?1:0),"only confirmed title requests profile refresh");return checks;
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

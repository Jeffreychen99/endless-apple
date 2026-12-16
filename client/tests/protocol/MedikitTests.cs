using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class MedikitTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static ItemDescriptor Item(int variant=0)=>ItemDescriptor.Parse([..N(118,2),..N(variant,1),1,1,1,1,1,1,1]);
    private static byte[] Actor(int id,string name,int x,int y,int direction=0,int hp=50)
    {var row=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(row,0);N(x,1).CopyTo(row,2);N(y,1).CopyTo(row,3);N(direction,1).CopyTo(row,10);N(hp,3).CopyTo(row,18);N(100,3).CopyTo(row,21);return [13,224,..System.Text.Encoding.ASCII.GetBytes(name),255,..row,255];}
    private static byte[] Bag(int amount)=>[241,226,..N(10,2),..N(70,2),..Item().ToArray(),..N(amount,4),..Item(1).ToArray(),..N(5,4)];
    private static byte[] Reply(int amount,int type=40)=>[2,100,..N(type,1),..Item().ToArray(),..N(amount,4),..N(9,2)];
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Medikit: "+why);checks++;}
        if(root is not null)Check(ItemCatalog.Load(root).Find(118) is {Name:"Medikit",Type:40,EffectTarget:0},"original Medikit type/target metadata");
        Check(WorldItemUse.SupportsItem(40,0) && !WorldItemUse.SupportsItem(40,1) && !WorldItemUse.SupportsItem(40,null),"only verified metadata enabled");
        var reply=Reply(2);var result=WorldItemUse.Parse(reply);
        Check(result is {Type:40,Remaining:2,Hp:null,Tp:null,Stamina:null,Attributes:null},"common consumption has no invented patient outcome");
        foreach(var bad in Enumerable.Range(0,reply.Length).Select(n=>reply[..n]).Append([..reply,1]))
        {try{WorldItemUse.Parse(bad);throw new Exception("Invalid medikit reply accepted");}catch(InvalidDataException){checks++;}}
        for(var direction=0;direction<4;direction++)checks+=await Run("success",direction);
        foreach(var scenario in new[]{"missing","diagonal","ambiguous","same-tile","patient-dead","cancel-review","copied","turn","sender-moved","target-moved","removed-reused","rename","metadata","scene","cancel-intent","refresh","sent-patient-moved","last","snapshot-first","duplicate","wrong-count","wrong-type","malformed","refused","failed-write"})checks+=await Run(scenario,0);
        return checks;
    }
    private static async Task<int> Run(string scenario,int direction)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Medikit {scenario}/{direction}: {why}");checks++;}
        var count=scenario=="last"?1:3;var effect=0;var item=Item();
        var world=new RechargedWorldState(42,equipmentType:id=>id==118?40:0,itemEffectTarget:id=>id==118?effect:null);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Receive(byte[] body,int key){body=body.ToArray();var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
        var x=10+(direction==3?1:direction==1?-1:0);var y=10+(direction==0?1:direction==2?-1:0);
        Receive(Actor(42,"Preview",10,10,direction),6);
        if(scenario!="missing")Receive(Actor(43,"Patient",scenario=="diagonal"?11:scenario=="same-tile"?10:x,scenario=="same-tile"?10:y,hp:scenario=="patient-dead"?0:50),6);
        if(scenario=="ambiguous")Receive(Actor(44,"Other",x,y),6);
        Receive(Bag(count),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);
        var requested=false;var done=false;var writes=0;var began=0L;
        peer.Written=data=>
        {
            var body=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(body[0]!=30 || body[1]!=13)return;
            writes++;Check(body.Length==13 && body.AsSpan(3).SequenceEqual(item.ToArray()),"ordinary raw30/13 carries only the exact descriptor, never a guessed target ID");
            Check(world.Player!.Hp==50 && world.Actors.Single(a=>a.Id==43).Hp==(scenario=="patient-dead"?0:50),"sending predicts no heal or resurrection");
            if(scenario=="failed-write")throw new IOException("Synthetic interrupted medikit write");
            if(scenario=="refused"){Receive([31,100,1],20);return;}
            if(scenario=="sent-patient-moved")world.Apply(Actor(43,"Patient",11,11));
            if(scenario=="snapshot-first")Receive(Bag(count-1),20);
            var ack=Reply(scenario=="wrong-count"?count:count-1,scenario=="wrong-type"?4:40);
            Receive(scenario=="malformed"?ack[..^1]:ack,20);if(scenario=="duplicate")Receive(ack,20);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!requested && w.Entered && w.Inventory is not null)
                {
                    requested=true;began=Environment.TickCount64;Check(!w.CanRequestUse(item) && !w.RequestUse(item),"ordinary Use cannot bypass named recipient review");
                    var choice=w.ChooseFrontItemUse(item);
                    if(scenario is "missing" or "diagonal" or "ambiguous" or "same-tile")
                    {Check(choice is null && !w.ItemUsePending && !w.InventoryUnsupported,"no unique facing player cannot authorize use");done=true;stop.Cancel();return;}
                    Check(choice is {PlayerId:43,Name:"Patient"} && w.CanUseFrontItem(choice),"unique facing patient and exact issued consent");
                    if(scenario=="cancel-review"){w.CancelFrontItemChoice(choice!);Check(!w.RequestFrontItemUse(choice!) && !w.InventoryUnsupported,"Cancel discards unsent consent without locking inventory");done=true;stop.Cancel();return;}
                    if(scenario=="copied"){Check(!w.RequestFrontItemUse(choice! with {}) && w.CanUseFrontItem(choice!),"copied consent cannot spend an item");done=true;stop.Cancel();return;}
                    Check(w.RequestFrontItemUse(choice!) && !w.RequestFrontItemUse(choice!),"one deliberate item use queued");
                    switch(scenario)
                    {
                        case "turn":w.Apply(Actor(42,"Preview",10,10,1));break;
                        case "sender-moved":w.Apply(Actor(42,"Preview",9,10));break;
                        case "target-moved":w.Apply(Actor(43,"Patient",11,11));break;
                        case "removed-reused":w.Apply([2,206,11,11,2,..N(42,2),255,255]);w.Apply(Actor(43,"Patient",x,y));break;
                        case "rename":w.Apply(Actor(43,"Replacement",x,y));break;
                        case "metadata":effect=1;break;
                        case "scene":w.Apply([3,216,1]);break;
                        case "cancel-intent":w.CancelMovementIntent();break;
                        case "refresh":w.Apply(Actor(43,"Patient",x,y));break;
                    }
                    return;
                }
                if(writes>0 && !w.ItemUsePending)
                {
                    if(scenario=="duplicate")w.Apply(Reply(count-1));
                    var bad=scenario is "wrong-count" or "wrong-type" or "malformed";var refused=scenario=="refused";
                    Check(writes==1 && w.InventoryUnsupported==bad,"only ambiguous sent consumption locks the bag; no replay");
                    Check((w.Inventory!.Entries.SingleOrDefault(e=>e.Descriptor==item)?.Amount??0)==(bad || refused?count:count-1) && w.Inventory.Entries.Single(e=>e.Descriptor==Item(1)).Amount==5,"exact count and descriptor variant preserved");
                    Check(w.Player!.Hp==50 && w.Actors.Single(a=>a.Id==43).Hp==(scenario=="patient-dead"?0:50),"consumption/refusal never invents either player's health");done=true;stop.Cancel();
                }
            },stop.Token,tick:w=>
            {
                if(requested && scenario is "turn" or "sender-moved" or "target-moved" or "removed-reused" or "rename" or "metadata" or "scene" or "cancel-intent" && Environment.TickCount64-began>300)
                {Check(writes==0 && !w.ItemUsePending && !w.InventoryUnsupported,"changed facing/identity/scene cancels before sending");done=true;stop.Cancel();}
            });
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(scenario=="failed-write"){Check(writes==1 && world.InventoryUnsupported,"interrupted write is unconfirmed and never repeated");done=true;}
        catch(OperationCanceledException){throw new Exception($"Medikit timeout {scenario}: {world.ItemUseStatus}");}
        Check(done,"bounded lifecycle");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}

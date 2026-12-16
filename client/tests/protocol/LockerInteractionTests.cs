using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class LockerInteractionTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static ItemDescriptor Item(int variant=0)=>ItemDescriptor.Parse([..N(2,2),..N(variant,1),1,1,1,1,1,1,1]);
    private static byte[] Bag(int amount=10,bool omit=false)=>[241,226,..N(20,2),..N(70,2),..(omit?Array.Empty<byte>():[..Item().ToArray(),..N(amount,4)]),..Item(1).ToArray(),..N(3,4)];
    private static byte[] Entries(int amount)=>[..(amount==0?Array.Empty<byte>():[..Item().ToArray(),..N(amount,3)]),..Item(1).ToArray(),..N(4,3)];
    private static byte[] Open(bool remote=false)=>[remote?(byte)38:(byte)36,241,..N(4,1),..N(4,1),..N(1000,3),..N(24,2),..N(20,2),..N(70,2),..Entries(5)];
    private static byte[] Deposit(int remaining=8)=>[2,241,..Item().ToArray(),..N(remaining,4),..N(18,2),..N(70,2),..Entries(7)];
    private static byte[] Withdraw(int amount,int remaining)=>[42,241,..Item().ToArray(),..N(amount,3),..N(20,2),..N(70,2),..Entries(remaining)];
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"partial","partial-mismatch","success","missing-bag","last-bag","last-stored","open-close","snapshot-first","wrong-identity","wrong-count","malformed","silent","close-sent","close-queued","stale","transition","remote","open-timeout","refused-slots","refused-capacity"})checks+=await Run(mode);
        return checks;
    }
    public static int RunRender(string root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var picking=new WorldPicking();picking.Reset(10,10);
        picking.Set(1,1,WorldPicking.NpcTarget(64008));Check(picking.NpcAt(1,1)==64008 && picking.LockerAt(1,1) is null && picking.DoorAt(1,1) is null,"NPC and locker target bands collide");
        picking.Set(1,1,WorldPicking.LockerTarget(249,249));Check(picking.LockerAt(1,1)==(249,249) && picking.NpcAt(1,1) is null && picking.DoorAt(1,1) is null && picking.ActorAt(1,1)==0,"Locker picking identity");
        picking.Set(1,1,0);Check(picking.LockerAt(1,1) is null,"Scenery did not occlude locker picking");
        picking.Set(1,1,WorldPicking.DoorTarget(7,7));Check(picking.DoorAt(1,1)==(7,7) && picking.LockerAt(1,1) is null,"Door and locker targets collide");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00021.emf")));
        Check(map.IsLocker(7,7) && !map.IsLocker(7,8),"Current bank locker metadata");
        var artwork=new WorldArtwork(root);
        _=WorldRenderer.Render(map,root,camera:new WorldCamera(7,8,390,480),artwork:artwork,picking:picking);
        var count=0;
        for(var y=0;y<picking.Height;y++)for(var x=0;x<picking.Width;x++)if(picking.LockerAt(x,y)==(7,7))
        {count++;if(picking.NpcAt(x,y) is not null || picking.ActorAt(x,y)!=0 || picking.DoorAt(x,y) is not null)throw new Exception("Rendered locker masquerades as another entity.");}
        Check(count>100,"Visible vault artwork has no locker hit pixels");
        return checks;
    }
    private static async Task<int> Run(string mode)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Locker "+mode+": "+why);checks++;}
        var clock=mode is "silent" or "open-timeout"?new ManualTimeProvider():null;var world=new RechargedWorldState(42,timeProvider:clock);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Bag(mode=="last-bag"?2:10,mode=="missing-bag"));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var phase=0;var transfers=0;var done=false;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=241)return;
            if(body[0] is 36 or 38)
            {Check(body.AsSpan(3).SequenceEqual(body[0]==36?[..N(4,1),..N(4,1),..N(1,1)]:[..N(0,1),..N(0,1)]),"open/view body");if(mode=="open-close")world.DismissLocker();if(mode!="open-timeout")Send(Open(mode=="remote"));else clock!.AdvanceTo(11000);return;}
            transfers++;
            Check(body.AsSpan(3,2).SequenceEqual([..N(4,1),..N(4,1)]) && body.AsSpan(5,10).SequenceEqual(Item().ToArray()),"vault and exact descriptor");
            Check(!world.RequestDrop(Item(),1) && !world.RequestUse(Item()) && !world.RequestMove(0) && !world.RequestLockerDeposit(Item(),1),"pending transfer isolation");
            if(body[0]==17)
            {
                Check(EoWire.Number(body.AsSpan(15,3))==2 && world.Inventory!.Entries[0].Amount==(mode=="last-bag"?2:10),"deposit not predicted");
                if(mode=="silent"){clock!.AdvanceTo(11000);return;}
                if(mode.StartsWith("refused-",StringComparison.Ordinal)){Send([31,241,..N(mode=="refused-slots"?0:1,1)]);return;}
                if(mode=="transition"){Send([3,216,..N(0,1)]);return;}
                if(mode=="close-sent"){world.DismissLocker();Check(world.LockerTransactionPending && !world.LockerVisible,"closing forgot a sent transfer");}
                if(mode=="wrong-identity"){var other=Deposit();Item(1).ToArray().CopyTo(other,2);Check(!world.Apply(other) && world.LockerTransactionPending,"wrong variant satisfied deposit");}
                if(mode=="snapshot-first")Send(Bag(8));
                var reply=Deposit(mode=="last-bag"?0:mode is "partial" or "partial-mismatch"?9:8);if(mode=="partial")N(6,3).CopyTo(reply,30);if(mode=="wrong-count")N(9,4).CopyTo(reply,12);if(mode=="malformed")reply=reply[..^1];Send(reply);
            }
            else if(body[0]==20)
            {var quantity=phase==10?(mode=="last-stored"?5:2):1;Check(EoWire.Number(body.AsSpan(15,3))==quantity,"withdraw amount width");Send(Withdraw(quantity,phase==10?5-quantity:phase==3?6:5));}
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(phase==0)
                {
                    phase=1;Check(!w.CanOpenLocker(9,9),"remote physical open admitted");
                    Check(mode=="remote"?w.RequestLockerView():w.RequestLockerOpen(4,4),"open refused");Check(!w.RequestLockerOpen(4,4),"duplicate opening admitted");return;
                }
                if(phase==1 && !w.LockerOpeningPending)
                {
                    if(mode=="open-timeout")
                    {Check(!w.InventoryUnsupported && w.OpenedLocker is null && !w.LockerTransactionPending,"opening timeout locked bag or authorized transfers");done=true;stop.Cancel();return;}
                    if(mode=="open-close")
                    {Check(!w.LockerVisible && w.Locker is null && w.OpenedLocker is null && !w.CanTransferLocker(Item(),1,false),"late open revived a dismissed vault");done=true;stop.Cancel();return;}
                    if(w.Locker is null)return;
                    if(mode=="remote")
                    {Check(w.OpenedLocker is null && !w.CanTransferLocker(Item(),1,false) && !w.RequestLockerWithdraw(Item(),1),"remote view authorized mutation");done=true;stop.Cancel();return;}
                    if(mode is "missing-bag" or "last-stored")
                    {phase=10;Check(w.RequestLockerWithdraw(Item(),mode=="last-stored"?5:2),"new/last stack withdrawal refused");return;}
                    phase=2;Check(w.OpenedLocker==(4,4),"physical coordinates not confirmed");Check(!w.CanTransferLocker(Item(),0,false) && !w.CanTransferLocker(Item(),16194277,false),"invalid quantity admitted");
                    Check(w.RequestLockerDeposit(Item(),2),"deposit refused");
                    if(mode=="close-queued")w.DismissLocker();
                    if(mode=="stale")w.Apply(Bag(9));return;
                }
                if(phase==2 && !w.LockerTransactionPending)
                {
                    if(mode.StartsWith("refused-",StringComparison.Ordinal))
                    {
                        Check(!w.InventoryUnsupported && w.Inventory!.Entries[0].Amount==10 && w.Locker!.Entries[0].Amount==5,"refusal changed or locked inventory");
                        Check(w.LockerStatus?.Contains(mode=="refused-slots"?"slots":"capacity",StringComparison.Ordinal)==true,"missing refusal reason");
                        Check(w.CanTransferLocker(Item(),1,false),"refusal incorrectly requires reconnect");done=true;stop.Cancel();return;
                    }
                    if(mode is "partial-mismatch" or "wrong-count" or "malformed" or "silent" or "transition")
                    {Check(w.InventoryUnsupported && w.Inventory!.Entries[0].Amount==10 && !w.RequestLockerDeposit(Item(),1),"ambiguous transfer changed/unlocked bag");done=true;stop.Cancel();return;}
                    if(mode is "close-queued" or "stale")
                    {Check(transfers==0 && !w.InventoryUnsupported && w.Inventory!.Entries[0].Amount==(mode=="stale"?9:10),"stale/closed queued transfer sent");done=true;stop.Cancel();return;}
                    if(mode=="partial")
                    {Check(!w.InventoryUnsupported && w.Inventory!.Entries[0].Amount==9 && w.Locker!.Entries[0].Amount==6 && w.LockerOutcome==WorldActionOutcome.Confirmed,"partial deposit conserved both quantities");Check(transfers==1 && w.LockerStatus!.Contains("1 of 2"),"partial transfer was not replayed and explains accepted quantity");done=true;stop.Cancel();return;}
                    if(mode=="last-bag")
                    {Check(!w.Inventory!.Entries.Any(e=>e.Descriptor==Item()) && w.Locker!.Entries[0].Amount==7,"last deposit left a ghost stack");done=true;stop.Cancel();return;}
                    if(mode=="close-sent")
                    {Check(!w.LockerVisible && w.Inventory!.Entries[0].Amount==8 && w.Locker!.Entries[0].Amount==7,"closed transfer result lost/reopened");done=true;stop.Cancel();return;}
                    Check(w.Inventory!.Entries[0].Amount==8 && w.Locker!.Entries[0].Amount==7,"deposit reconciliation");
                    var bag=w.Inventory;Check(!w.Apply(Deposit()) && ReferenceEquals(bag,w.Inventory),"duplicate deposit mutated bag");
                    phase=3;Check(w.RequestLockerWithdraw(Item(),1),"withdraw refused");return;
                }
                if(phase==10 && !w.LockerTransactionPending)
                {Check(w.Inventory!.Entries.Single(e=>e.Descriptor==Item()).Amount==(mode=="last-stored"?15:2),"withdraw into absent bag stack failed");Check((w.Locker!.Entries.FirstOrDefault(e=>e.Descriptor==Item())?.Amount??0)==(mode=="last-stored"?0:3),"last stored stack not removed");done=true;stop.Cancel();return;}
                if(phase==3 && !w.LockerTransactionPending)
                {Check(w.Inventory!.Entries[0].Amount==9 && w.Locker!.Entries[0].Amount==6,"first withdrawal");phase=4;Check(w.RequestLockerWithdraw(Item(),1),"second withdrawal refused");return;}
                if(phase==4 && !w.LockerTransactionPending)
                {
                    Check(transfers==3 && w.Inventory!.Entries[0].Amount==10 && w.Locker!.Entries[0].Amount==5,"withdraw quantity treated as absolute bag count");
                    Check(w.Inventory!.Entries.Single(e=>e.Descriptor==Item(1)).Amount==3 && w.Locker!.Entries.Single(e=>e.Descriptor==Item(1)).Amount==4,"other variant changed");
                    w.DismissLocker();Check(!w.LockerVisible && !w.CanTransferLocker(Item(),1,false),"closed vault stayed authorized");done=true;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"Locker {mode} stalled at {phase}: {world.LockerStatus}",e);}
        Check(done,"fixture incomplete");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {if(buffer.IsEmpty)return 0;var value=await input.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}

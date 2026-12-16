using System.Buffers;
using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class ResponsivenessTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Responsiveness: "+why);checks++;}
        var scheduling=new SessionWorkScheduler();
        for(var i=1;i<=64;i++)Check(scheduling.YieldAfterNetwork()==(i%16==0),"buffered packet bursts periodically release the owner context");
        var bytes=Enumerable.Range(0,200000).Select(i=>(byte)(i%251)).ToArray();
        var peer=new PumpPeer(bytes);
        await using(var pump=new WorldReceivePumpStream(peer,CancellationToken.None))
        {
            await peer.ReadAhead.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Check(peer.Reads==9,"background reads progress without UI/consumer and stop at bounded capacity");
            await pump.WriteAsync(new byte[]{3,4,5});Check(peer.Written.SequenceEqual(new byte[]{3,4,5}),"one ordered write passes through without batching delay");
            using var received=new MemoryStream();var scratch=new byte[137];int count;
            while((count=await pump.ReadAsync(scratch))>0)received.Write(scratch,0,count);
            Check(received.ToArray().SequenceEqual(bytes),"fragmented consumers preserve every byte through EOF");
        }
        Check(peer.Closed,"session exit closes the underlying reader");
        using(var canceled=new CancellationTokenSource())
        {
            await using var pump=new WorldReceivePumpStream(new PumpPeer([1,2,3]),CancellationToken.None);
            canceled.Cancel();
            try{await pump.ReadAsync(new byte[1],canceled.Token);throw new Exception("Canceled read accepted");}
            catch(OperationCanceledException){checks++;}
        }
        await using(var pump=new WorldReceivePumpStream(new FailedPeer(),CancellationToken.None))
        {
            try{await pump.ReadAsync(new byte[1]);throw new Exception("Socket failure swallowed");}
            catch(IOException error){Check(error.Message=="Synthetic socket failure","receive errors reach the session owner");}
        }
        var pool=new TrackingPool();
        var payload=new byte[8192*1024+17];Array.Fill(payload,(byte)197);
        await using(var pump=new WorldReceivePumpStream(new MemoryStream(payload),CancellationToken.None,pool))
        {
            var part=new byte[4093];var total=0;int read;
            while((read=await pump.ReadAsync(part))>0)
            {Check(part.AsSpan(0,read).IndexOfAnyExcept((byte)197)<0,"pooled receive exposes only initialized bytes");total+=read;}
            Check(total==payload.Length,"pooled reads preserve partial final chunk");
        }
        Check(pool.Outstanding==0 && pool.Created<=10,"bounded read-ahead reuses at most ten buffers and releases all leases");
        Console.WriteLine($"Receive buffer allocation: prior {payload.Length+8192:N0} payload bytes; pooled {pool.Created*8192:N0} bytes ({pool.Created} buffers) for {payload.Length:N0} received bytes.");
        foreach(var fault in new[]{false,true})
        {
            var cleanup=new TrackingPool();
            await using(var pump=new WorldReceivePumpStream(fault?new FailedPeer():new MemoryStream(payload),CancellationToken.None,cleanup))
            {
                try{await pump.ReadAsync(new byte[1]);}catch(IOException)when(fault){}
            }
            Check(cleanup.Outstanding==0,"failure/early disposal returns pending, queued and partially read buffers");
        }
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        byte[] N(int v,int n)=>EoWire.Number(v,n);
        var world=new RechargedWorldState(42);
        world.Apply([3,216,1]);
        world.Apply([WorldNpcAttackMotion.DomainAction,220,..N(99,2),..N(3,1)]);
        Check(world.EntityVisibilityNotice is null,"routine appearance recovery is silent without inventing coordinates");
        Check(world.Npcs.Count==0 && world.TakeAppearanceRequest(session) is not null,"unknown attacking NPC requests real appearance during transition; no fabricated identity");
        world.Apply([WorldNpcAttackMotion.DomainAction,220,..N(99,2),..N(3,1)]);
        Check(world.TakeAppearanceRequest(session) is null,"repeated attack packets cannot flood appearance recovery");
        world.Apply([13,220,..N(99,2),..N(2,2),..N(3,1),..N(4,1),..N(3,1),255]);
        world.Apply([22,216,1]);
        Check(world.EntityVisibilityNotice is null,"real appearance resolves the persistent warning");
        Check(world.Npcs.Single() is {Id:99,DefinitionId:2,X:3,Y:4},"early destination NPC survives stair/map completion");
        var cross=new RechargedWorldState(42);
        cross.Apply([3,216,..N(2,1),..N(200,2),..N(0,2),..N(0,2),..N(135,3),..N(1,2)]);
        cross.Apply([13,220,..N(17,2),..N(2,2),..N(3,1),..N(4,1),..N(3,1),255]);
        var completion=Enumerable.Repeat((byte)1,19).ToArray();completion[0]=22;completion[1]=216;N(2,1).CopyTo(completion,2);N(200,2).CopyTo(completion,3);cross.Apply(completion);
        Check(cross.CurrentMapId==200 && cross.Npcs.Single().Id==17,"cross-map stair completion retains early destination enemies");
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        world.Apply([13,224,.."Fixture"u8.ToArray(),255,..actor,255]);
        world.Apply([35,220,..N(100,2),..N(0,1),..N(1,1),..N(42,2),..N(90,1),..N(1,1),..N(10,4),..N(0,1)]);
        Check(world.Player?.Hp==90 && world.TakeAppearanceRequest(session) is not null,"unknown source damage applies immediately and recovers its missing sprite");
        Check(world.EntityVisibilityNotice=="Unseen attacker—refreshing…","damage from unknown attacker remains visible after request drains");
        world.Apply([27,220,..N(100,2)]);
        Check(world.EntityVisibilityNotice is null,"confirmed disappearance resolves missing attacker");
        world.Apply([WorldNpcAttackMotion.DomainAction,220,..N(101,2),..N(3,1)]);
        world.Apply([2,206,..N(0,1),..N(0,1),..N(2,1),255,255]);
        Check(world.EntityVisibilityNotice is null && world.TakeAppearanceRequest(session) is null,"authoritative empty NPC list resolves stale warning and queued request");
        world.Apply([WorldNpcAttackMotion.DomainAction,220,..N(102,2),..N(3,1)]);
        world.Apply([3,216,1]);
        Check(world.EntityVisibilityNotice is null,"new scene clears old missing entities");
        Check(NpcBodyArtwork.VisibleGraphic(1,false,13,id=>id==13)==13,"valid action art is preserved");
        Check(NpcBodyArtwork.VisibleGraphic(1,false,13,id=>id==1)==1,"blank attack falls back to visible standing pose");
        Check(NpcBodyArtwork.VisibleGraphic(1,true,15,id=>id==1)==1,"missing rear art still retains a real visible body");
        Check(NpcBodyArtwork.VisibleGraphic(1,false,13,_=>false) is null,"missing entire asset does not invent a monster");
        var appearanceClock=new ManualTimeProvider();var expectedWorld=new RechargedWorldState(42,timeProvider:appearanceClock);
        expectedWorld.Apply([2,206,..N(7,1),..N(8,1),..N(2,1),255,..N(92,2),255]);
        Check(expectedWorld.TakeAppearanceRequest(session) is null,"visibility IDs wait non-blockingly for their companion appearance");
        expectedWorld.Apply([13,220,..N(92,2),..N(2,2),..N(3,1),..N(4,1),..N(3,1),255]);
        appearanceClock.AdvanceTo(300);
        Check(expectedWorld.TakeAppearanceRequest(session) is null,"normal appearance arrival eliminates the auxiliary recovery write");
        expectedWorld.Apply([2,206,..N(7,1),..N(8,1),..N(2,1),255,..N(93,2),255]);
        appearanceClock.AdvanceTo(499);Check(expectedWorld.TakeAppearanceRequest(session) is null,"expected appearance recovery is still deferred before its deadline");
        appearanceClock.AdvanceTo(500);Check(expectedWorld.TakeAppearanceRequest(session) is not null,"genuinely missing appearance still recovers after bounded grace");
        var coverage=new RechargedWorldState(42);
        coverage.Apply([2,206,..N(7,1),..N(8,1),..N(2,1),255,255]);
        Check(coverage.NpcVisibilityCoverage==new WorldEntityCoverage(7,8,18),"coverage anchors to a full server NPC list");
        coverage.Apply([2,206,..N(8,1),..N(8,1),..N(0,1)]);
        Check(coverage.NpcVisibilityCoverage?.X==7,"ordinary replies and prediction cannot move the coverage center");
        coverage.Apply([3,216,1]);Check(coverage.NpcVisibilityCoverage is null,"scene replacement invalidates old map coverage");
        return checks;
    }
    private sealed class TrackingPool:ArrayPool<byte>
    {
        private readonly Stack<byte[]> available=new();
        private readonly HashSet<byte[]> leased=new();
        public int Created;public int Outstanding{get{lock(available)return leased.Count;}}
        public override byte[] Rent(int minimumLength)
        {
            lock(available)
            {
                var buffer=available.Count>0?available.Pop():Create(minimumLength);
                if(!leased.Add(buffer))throw new Exception("Duplicate receive lease");
                return buffer;
            }
        }
        private byte[] Create(int length){Created++;return new byte[length];}
        public override void Return(byte[] array,bool clearArray=false)
        {
            lock(available)
            {
                if(!leased.Remove(array) || array.AsSpan().IndexOfAnyExcept((byte)0)>=0)
                    throw new Exception("Receive buffer leaked data or was returned twice");
                available.Push(array);
            }
        }
    }
    private sealed class FailedPeer:MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)=>ValueTask.FromException<int>(new IOException("Synthetic socket failure"));
    }
    private sealed class PumpPeer(byte[] bytes):MemoryStream(bytes)
    {
        public int Reads;public bool Closed;public byte[] Written=[];
        public TaskCompletionSource ReadAhead=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {var result=base.ReadAsync(buffer,token);if(Interlocked.Increment(ref Reads)==9)ReadAhead.TrySetResult();return result;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default){Written=data.ToArray();return ValueTask.CompletedTask;}
        protected override void Dispose(bool disposing){Closed=true;base.Dispose(disposing);}
    }
}

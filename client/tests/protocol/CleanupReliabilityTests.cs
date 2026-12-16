using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;

internal static class CleanupReliabilityTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        void Reject(Action action){try{action();throw new Exception("Invalid activity transition accepted");}catch(InvalidOperationException){checks++;}}
        var owner=new PlaytestActivityOwner();var mine=new PlaytestCommand(1,"walk",X:3,Y:4,Target:7);
        owner.Begin(mine,mining:true);Check(owner.Kind==PlaytestActivityKind.Mining,"mining owns its movement phase");
        owner.Combat.Damage=99;owner.Combat.Definition=12;owner.Movement.ExpectedX=4;owner.Mining.SideCheckedAt=111;
        Reject(()=>owner.Begin(new(2,"fight")));Reject(()=>owner.Advance(mine with {Id=2,Op="face"}));
        Reject(()=>owner.RetargetMining(mine with {Target=8}));owner.RetargetMining(mine with {X=4,Y=5});
        Check(owner.Command is {Id:1,Target:7,X:4,Y:5},"mining retarget changes only its side");
        owner.Advance(owner.Command! with {Op="face"});owner.Advance(owner.Command! with {Op="gather"});
        Check(owner.Kind==PlaytestActivityKind.Mining && owner.Movement.ExpectedX is null,"phase handoff preserves node and clears old step");
        Reject(()=>owner.Advance(owner.Command! with {Op="walk"}));
        owner.Recovery.Target=(1,12);owner.BeginRecovery(true,true);
        Check(owner.Kind==PlaytestActivityKind.Recovery && owner.Command is null && !owner.Mining.Sequence && owner.Recovery.Target==(1,12),"recovery preempts input but retains the actual threat");
        Reject(()=>owner.Begin(new(2,"fight")));owner.Recovery.End();owner.Begin(new(2,"fight"));
        Check(owner.Kind==PlaytestActivityKind.Combat && owner.Combat.Damage==0 && owner.Combat.Definition is null && owner.Mining.SideCheckedAt==0 && owner.Recovery.Target is null,"fresh combat cannot inherit previous activity state");
        owner.Complete();owner.Begin(new(3,"walk",GroundCollection:true,Target:77));owner.Advance(owner.Command! with {Op="pickup"});
        Check(owner.Kind==PlaytestActivityKind.Interaction && owner.Command.Target==77,"ground pickup retains its identity");owner.Complete();
        Check(owner.Kind==PlaytestActivityKind.Idle,"terminal activity returns to idle");
        var held=new PlaytestCommand(4,"fight",Target:7,HoldPosition:true,HuntContinuation:true,X:3,Y:4);
        owner.Begin(held);owner.RetargetHeldFight(held with {Target=8});
        Check(owner.Command is {Target:8,X:3,Y:4},"held blocker retarget preserves anchor and request identity");
        Reject(()=>owner.RetargetHeldFight(owner.Command! with {X=4}));
        owner.Combat.Attacks=1;Reject(()=>owner.RetargetHeldFight(owner.Command! with {Target=9}));owner.Complete();
        var random=new Random(404);
        for(var run=0;run<200;run++)
        {
            var walls=Enumerable.Range(0,40).Select(_=>(random.Next(15),random.Next(15))).ToHashSet();
            bool Step(int fx,int fy,int x,int y)=>!walls.Contains((x,y)) && !(fx==5 && x==6 && fy%2==0);
            int Cost(int x,int y)=>(x+y)%3;
            var counted=0;bool Counted(int fx,int fy,int x,int y){counted++;return Step(fx,fy,x,y);}
            var full=WorldPathfinder.CompleteRoute(15,15,0,0,14,14,Counted,Cost);var fullCalls=counted;counted=0;
            var first=WorldPathfinder.RouteWithCost(15,15,0,0,14,14,Counted,Cost);
            Check(fullCalls==counted && full?.Path==first?.Path && full?.Cost==first?.Cost,"complete path uses the same single A* search/tie order");
            if(full is null)continue;
            Check(full.Tiles[0]==(0,0) && full.Tiles[^1]==(14,14) && full.Tiles.Count==full.Path.Steps+1,"complete ancestry has exact endpoints/length");
            var cost=0;for(var i=1;i<full.Tiles.Count;i++)
            {var a=full.Tiles[i-1];var b=full.Tiles[i];Check(Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)==1 && Step(a.X,a.Y,b.X,b.Y),"every reconstructed edge is legal");cost+=1+Cost(b.X,b.Y);}
            Check(cost==full.Cost,"complete route cost matches all reconstructed edges");
        }
        Check(WorldPathfinder.CompleteRoute(3,3,1,1,1,1,(_,_,_,_)=>false) is {Tiles.Count:1,Path.Steps:0},"zero-length route includes origin");
        Check(WorldPathfinder.CompleteRoute(251,3,1,1,2,2,(_,_,_,_)=>true) is null,"full path preserves bounded dimensions");
        var diag=new SkillRequestDiagnostic("dash",1,2,6,100);
        diag.Writing(110);diag.Written(120);for(var i=0;i<80;i++)diag.Packet((byte)i,9,7,130+i);
        Check(diag.Snapshot(220) is {IncomingPackets:80,Headers.Count:32,UnrecordedHeaderPackets:48,WriteStartedMilliseconds:10,WriteCompletedMilliseconds:20},"skill diagnostic bounds metadata and separates write time");
        Check(diag.Finish("timeout",7100),"first diagnostic completion wins");diag.Packet(1,2,3,7200);
        Check(!diag.Finish("confirmed",7200) && diag.Snapshot(9000) is {Outcome:"timeout",ElapsedMilliseconds:7000,IncomingPackets:80},"late packets cannot rewrite frozen timeout evidence");
        foreach(var dash in new[]{false,true})checks+=await DelayedWrite(dash);
        return checks;
    }
    private static async Task<int> DelayedWrite(bool dash)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] N(int n,int width)=>EoWire.Number(n,width);
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock)
        {DashCanStep=(_,_,_,_)=>true,SkillUseDefinition=_=>new(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000}};
        using var peer=new DelayedPeer(dash);using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Receive(byte[] packet,int key){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Input.Receive(EoWire.Frame(RechargedSession.Transform(packet,key,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(8,1).CopyTo(actor,2);N(8,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Receive([13,224,.."Synthetic"u8.ToArray(),255,..actor,255],6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive([241,103,..N(6,2),..N(0,2)],20);
        var requested=false;var written=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);TaskCompletionSource? pulse=null;var expired=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorldSkillRequestDiagnostic? Diagnostic()=>dash?world.LastDashDiagnostic:world.LastSkillRefreshDiagnostic;
        var budget=dash?7000:10000;
        void Observe(RechargedWorldState w)
        {
            if(w.Entered && w.Skills is not null && !requested){requested=true;Check(dash?w.RequestSkill(6):w.RequestSkills(),"request queued");}
            if(Diagnostic()?.WriteCompletedMilliseconds is not null)written.TrySetResult();
            if(Diagnostic()?.Outcome=="timeout")expired.TrySetResult();
        }
        var running=world.RunAsync(peer,session,new(1,21,0,0,164){SessionId=42},Observe,stop.Token,tick:w=>{Observe(w);pulse?.TrySetResult();});
        async Task Signal(Task signal)
        {
            if(await Task.WhenAny(signal,running).WaitAsync(stop.Token)==running)
            {await running;throw new Exception("Session ended before diagnostic milestone.");}
            await signal.WaitAsync(stop.Token);
        }
        await peer.Blocked.Task.WaitAsync(stop.Token);clock.AdvanceTo(4500);peer.Release.TrySetResult();await Signal(written.Task);
        Check(Diagnostic() is {WriteStartedMilliseconds:0,WriteCompletedMilliseconds:4500,Outcome:"waiting"},"actual delayed socket write is measured");
        for(var at=4600;at<=4500+budget;at+=100)
        {
            await clock.WaitForTimerDueAsync(at,stop.Token);
            pulse=new(TaskCreationOptions.RunContinuationsAsynchronously);clock.AdvanceTo(at);await Signal(pulse.Task);
            if(at<4500+budget)Check(dash?world.DashOutcome==WorldActionOutcome.Sent:world.SkillsPending,"full server-response budget survives slow write");
        }
        await Signal(expired.Task);
        Check(peer.Requests==1 && Diagnostic()?.Outcome=="timeout","missing response expires exactly once with no replay");
        Check(dash?world.DashPending && !world.CanRequestMovement:world.Skills is not null,"uncertainty retains movement lock or prior good roster");
        stop.Cancel();try{await running;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(Diagnostic()?.Outcome=="timeout","session cleanup retains failure evidence");return checks;
    }
    private sealed class DelayedPeer(bool dash):Stream
    {
        public SyntheticPeerStream Input {get;}=new();
        public TaskCompletionSource Blocked {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Requests;
        public override ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default)=>Input.ReadAsync(b,token);
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default)
        {
            var packet=RechargedSession.Transform(b.Span[2..],9,false);
            if(dash?packet[0]==20&&packet[1]==31:packet[0]==61&&packet[1]==16)
            {Requests++;Blocked.TrySetResult();await Release.Task.WaitAsync(token);}
        }
        protected override void Dispose(bool disposing){if(disposing)Input.Dispose();base.Dispose(disposing);}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int n)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int n)=>throw new NotSupportedException();
        public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}

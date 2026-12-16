using System.Diagnostics;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class ClientCadenceTests
{
    public static async Task<int> RunAsync(string root)
    {
        var checks=Run(root);long now=0;var presented=0;
        var map=new WorldMap("Synthetic",2,2,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var input=new WorldFrameInput(map,1,0,32,32,1,[],[],[],System.Collections.Frozen.FrozenSet<(int,int)>.Empty,null,[],[],[],null,false,null,null,null,true,0);
        TaskCompletionSource pulse=new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var owner=new Endless.Apple.iOS.WorldSessionPresentation(new(root,new(root)),_=>0,_=>true,(_,_,_,_)=>{presented++;pulse.TrySetResult();},stop.Token,milliseconds:()=>now);
        var observedReady=0;
        owner.Rendering.WorkerReady=(ready,continued)=>{if(ready<=0 || continued<ready)throw new Exception("Worker readiness timing order");observedReady++;};
        owner.Queue(input,wakeLoop:false);await pulse.Task.WaitAsync(stop.Token);
        pulse=new(TaskCreationOptions.RunContinuationsAsynchronously);now=1000;owner.Queue(input,wakeLoop:false);await pulse.Task.WaitAsync(stop.Token);
        now=2000;for(var i=0;i<1000;i++)owner.Queue(input,wakeLoop:false);
        if(owner.Rendering.Requests!=2 || presented!=2)throw new Exception("Settled presentation owner queued redundant frames");checks++;
        pulse=new(TaskCreationOptions.RunContinuationsAsynchronously);owner.Invalidate();owner.Queue(input,wakeLoop:false);await pulse.Task.WaitAsync(stop.Token);
        if(presented!=3)throw new Exception("Invalidation did not restore presentation");checks++;
        if(observedReady!=presented)throw new Exception("Diagnostic observer changed presentation count");checks++;
        using var canceled=new CancellationTokenSource();canceled.Cancel();
        try{await owner.WaitAsync(true,false,canceled.Token);throw new Exception("Canceled wake was not observed");}catch(OperationCanceledException){checks++;}
        await owner.DisposeAsync();owner.Invalidate();owner.ClearPending();owner.Queue(input);checks++;
        var own=new WorldActor(1,"Fixture",0,0,3,0,0,1,0,100,100,new int[9]);
        var older=input with {PlayerId=1,Actors=[own]};var newer=older with {Actors=[own with {X=1}],LocalStepStartedMilliseconds=100};
        var complete=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var eligibilityChecks=0;
        Endless.Apple.iOS.WorldRenderCoordinator? motionOwner=null;
        await using(motionOwner=new(new(root,new(root)),_=>
        {
            if(++eligibilityChecks==2)motionOwner!.Queue(newer);
            return true;
        },(captured,_,_,_)=>
        {
            if(captured.Actors[0].X!=1)throw new Exception("Old in-flight local pose was assigned after a newer step was queued");
            complete.TrySetResult();
        },stop.Token))
        {
            motionOwner.Queue(older);await complete.Task.WaitAsync(stop.Token);await motionOwner.DisposeAsync();
            if(motionOwner.DiscardedFrames!=1 || motionOwner.PresentedFrames!=1)throw new Exception("Local pose supersession did not drop exactly the obsolete image");checks++;
        }
        var observed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var freshPresented=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deferredChecks=0;var staleAssigned=0;
        Endless.Apple.iOS.WorldRenderCoordinator? deferred=null;
        await using(deferred=new(new(root,new(root)),_=>
        {
            if(++deferredChecks==2){deferred!.Observe(newer);observed.TrySetResult();}
            return true;
        },(captured,_,_,_)=>
        {
            if(captured.Actors[0].X==0)staleAssigned++;
            freshPresented.TrySetResult();
        },stop.Token))
        {
            deferred.Queue(older);await observed.Task.WaitAsync(stop.Token);
            deferred.Queue(newer);await freshPresented.Task.WaitAsync(stop.Token);await deferred.DisposeAsync();
            if(staleAssigned!=0 || deferred.DiscardedFrames!=1)throw new Exception("A newer local snapshot awaiting the display pulse did not invalidate old raster work");checks++;
        }
        var display=new TestFramePulse();var pulsePresented=0;
        TaskCompletionSource nextPresented=new(TaskCreationOptions.RunContinuationsAsynchronously);
        now=0;
        await using(var paced=new Endless.Apple.iOS.WorldSessionPresentation(new(root,new(root)),_=>0,_=>true,
            (_,_,_,_)=>{pulsePresented++;nextPresented.TrySetResult();},stop.Token,milliseconds:()=>now,display:display))
        {
            async Task PresentNext()
            {
                for(var i=0;i<1000 && !paced.AwaitingDisplay;i++)await Task.Delay(1,stop.Token);
                if(!paced.AwaitingDisplay)throw new Exception("Completed raster never reached its presentation boundary");
                display.Fire();
                if(!nextPresented.Task.IsCompleted)throw new Exception("Ready frame was deferred beyond its display callback");
                await nextPresented.Task.WaitAsync(stop.Token);
            }
            for(var i=0;i<1000;i++)paced.Queue(input with {MovementHeld=true});
            if(paced.Rendering.Requests!=0 || !display.Enabled)throw new Exception("Display-paced snapshots rendered before a refresh");checks++;
            display.Fire();await PresentNext();
            if(pulsePresented!=1)throw new Exception("Snapshot burst did not coalesce to one display frame");checks++;
            nextPresented=new(TaskCreationOptions.RunContinuationsAsynchronously);now=32;await PresentNext();
            if(pulsePresented!=2)throw new Exception("Active display pulse was gated by the timer deadline");checks++;
            paced.ClearPending();
            if(display.Enabled)throw new Exception("Cleared display work remained active");checks++;
        }
        if(display.Enabled || display.Subscribers!=0)throw new Exception("Disposed presentation retained the display callback");checks++;
        return checks;
    }
    private sealed class TestFramePulse:Endless.Apple.iOS.IWorldFramePulse
    {
        public event Action? Tick;
        internal bool Enabled {get;private set;}
        public bool Active {set=>Enabled=value;}
        internal int Subscribers=>Tick?.GetInvocationList().Length??0;
        internal void Fire()=>Tick?.Invoke();
    }
    private static int Run(string root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Client cadence: "+why);checks++;}
        var map=new WorldMap("Synthetic",20,20,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var actor=new WorldActor(1,"Synthetic",5,5,0,0,0,1,0,100,100,new int[9]);
        var motionGate=new Endless.Apple.iOS.LocalMotionFrameGate();
        Check(motionGate.Changed(actor,1,0),"first local snapshot initializes immediate motion gate");
        Check(!motionGate.Changed(actor with {Hp=90},1,0),"HP/nearby updates do not bypass frame coalescing as motion");
        Check(motionGate.Changed(actor with {X=6},1,0),"sent local destination bypasses the deferred HUD refresh");
        var dashActor=actor with {X=8,DashPresentation=new(6,5,8,5,1000)};
        Check(motionGate.Changed(dashActor,1,0),"predictive Dash starts before durable HUD work");
        Check(!motionGate.Changed(dashActor with {Hp=80},1,0),"matching Dash snapshot cannot restart immediate motion work");
        Check(motionGate.Changed(dashActor,1,1),"authoritative correction wakes motion even at the same destination");

        var input=new WorldFrameInput(map,1,0,390,480,1,[actor],[],[],System.Collections.Frozen.FrozenSet<(int,int)>.Empty,null,[],[],[],1,false,null,null,null,true,0);
        MeasureCadence(input);
        var cadence=new WorldFrameCadence(_=>0);cadence.SetMapInterval(map,int.MaxValue);
        Check(cadence.ShouldRender(input,0),"initial frame is immediate");
        var draws=1;
        for(var t=1;t<=10000;t++)if(cadence.ShouldRender(input with {AnimationClockMilliseconds=t,AnimationFrame=t/250%4},t))draws++;
        Check(draws<=26 && cadence.DelayMilliseconds(10000)==1000,"static scene settles, then skips unchanged frames");
        var stillDraws=draws;for(var t=10001;t<20000;t++)if(cadence.ShouldRender(input,t))draws++;
        Check(draws==stillDraws,"no repeated raster work for a settled static scene");
        var viewed=input with {ViewRevision=2};Check(cadence.ShouldRender(viewed,20001),"camera/UI changes wake immediately");
        var moving=viewed with {MovementHeld=true,Destination=(6,5)};
        Check(cadence.ShouldRender(moving,20002) && cadence.DelayMilliseconds(20002)==33,"local movement retains the 33 ms baseline");
        Check(cadence.ShouldRender(moving,20035),"moving scene continues without server packets");
        cadence.Invalidate();Check(cadence.ShouldRender(moving,20036),"resume invalidation cannot leave a stale image");
        var burst=new WorldFrameCadence(_=>0);burst.ShouldRender(input,0);var backgroundDraws=1;
        for(var t=1;t<=1000;t++)
            if(burst.ShouldRender(input with {Npcs=[new(2,8,6+t%2,5,0)]},t))backgroundDraws++;
        Check(backgroundDraws<=32,"background NPC bursts respect the 33 ms presentation cadence");
        Check(burst.ShouldRender(input with {MovementHeld=true,Destination=(6,5)},1001),"local movement bypasses background coalescing");
        Check(burst.ShouldRender(input with {Actors=[actor with {Hp=90}]},1002),"local damage redraw is immediate");
        var newest=input with {Actors=[actor with {Hp=90}],Npcs=[new(2,8,9,5,0)]};
        Check(!burst.ShouldRender(newest,1003) && burst.ShouldRender(newest,1035),"coalesced latest snapshot renders at its deadline");
        var localFrames=new WorldFrameCadence(_=>0);var active=input with {MovementHeld=true};var highRate=0;
        for(var t=0;t<1000;t++)if(localFrames.ShouldRender(active,t))highRate++;
        Check(highRate is >=30 and <=32,"baseline walking retains roughly30fps");
        var trial=new WorldFrameCadence(_=>0,localFrameMilliseconds:16);var trialFrames=0;
        for(var t=0;t<1000;t++)if(trial.ShouldRender(active,t))trialFrames++;
        Check(trialFrames is >=60 and <=64,"offline60fps comparison uses the same deadline path");
        var npcInput=input with {Npcs=[new(2,8,6,5,0)]};var idle=new WorldFrameCadence(_=>1);idle.SetMapInterval(map,int.MaxValue);
        idle.ShouldRender(npcInput,0);for(var t=33;t<900;t+=33)idle.ShouldRender(npcInput,t);
        Check(idle.ShouldRender(npcInput,900) && idle.DelayMilliseconds(900)==100,"NPC idle ticks retain original 100 ms boundaries");
        var terrain=new WorldFrameCadence(_=>0);terrain.SetMapInterval(map,250);terrain.ShouldRender(input,0);
        for(var t=33;t<900;t+=33)terrain.ShouldRender(input with {AnimationClockMilliseconds=t},t);
        terrain.ShouldRender(input with {AnimationClockMilliseconds=1000},1000);
        Check(terrain.DelayMilliseconds(1000)==250,"animated ground retains phase deadline");
        terrain.SetMapInterval(map,100);
        Check(!terrain.ShouldRender(input with {AnimationClockMilliseconds=1099},1099)
            && terrain.ShouldRender(input with {AnimationClockMilliseconds=1100},1100),"new environment fade pulls the next render deadline forward");
        var downedCadence=new WorldFrameCadence(_=>0,desktopLifeEffects:true);downedCadence.SetMapInterval(map,int.MaxValue);
        var downedInput=input with {Actors=[actor with {Downed=true,Hp=0,DeathStartedMilliseconds=null}]};
        downedCadence.ShouldRender(downedInput,0);downedCadence.ShouldRender(downedInput,1000);
        Check(downedCadence.DelayMilliseconds(1000)==100,"settled downed body retains the official100ms cadence without redundant33ms renders");
        var door=new WorldFrameCadence(_=>0);door.SetMapInterval(map,int.MaxValue);
        var doorInput=input with {SnapshotDeadlineMilliseconds=4000};door.ShouldRender(doorInput,0);
        for(var t=33;t<=825;t+=33)door.ShouldRender(doorInput,t);
        Check(door.DelayMilliseconds(3999)==1 && door.ShouldRender(doorInput,4000),"timed doors redraw at expiry without network traffic");
        var attack=new WorldFrameCadence(_=>0);attack.SetMapInterval(map,int.MaxValue);
        var attacking=input with {Actors=[actor with {AttackStartedMilliseconds=3000}]};attack.ShouldRender(attacking,3000);
        Check(attack.ShouldRender(attacking,3900) && attack.DelayMilliseconds(3900)==33,"attack animation keeps running after motion settles");
        var speechClock=new WorldFrameCadence(_=>0);speechClock.SetMapInterval(map,int.MaxValue);
        var speech=new WorldSpeech("Synthetic",0){DurationOverrideMilliseconds=2500};var talking=input with {Actors=[actor with {Speech=speech}]};speechClock.ShouldRender(talking,0);
        for(var t=33;t<=825;t+=33)speechClock.ShouldRender(talking,t);
        Check(speechClock.DelayMilliseconds(2499)==1 && speechClock.ShouldRender(talking,2500),"speech expiry is a scheduled redraw");
        var finiteEffects=new WorldFrameCadence(_=>0,_=>500);finiteEffects.SetMapInterval(map,int.MaxValue);
        var effectInput=input with {Effects=new[]{new WorldSceneEffect(1,5,5,3000)}};
        finiteEffects.ShouldRender(effectInput,3000);finiteEffects.ShouldRender(effectInput,3900);
        Check(finiteEffects.DelayMilliseconds(3900)==1000,"expired retained tile-effect history does not force permanent redraws");
        var clock=new ManualTimeProvider();var state=new RechargedWorldState(42,timeProvider:clock);var snapshots=new WorldSceneSnapshots();
        var empty=snapshots.Capture(state,map);Check(ReferenceEquals(empty,snapshots.Capture(state,map)),"unchanged world shares the complete scene snapshot");
        var data=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(data,0);EoWire.Number(100,3).CopyTo(data,18);
        state.Apply([13,224,.."Synthetic"u8.ToArray(),255,..data,255]);
        var populated=snapshots.Capture(state,map);Check(populated.Actors.Length==1 && empty.Actors.Length==0,"new capture leaves in-flight snapshot untouched");
        Check(ReferenceEquals(populated,snapshots.Capture(state,map)),"HUD and frame capture reuse identical actors/NPCs/resources");
        long doorNow=0;var doors=new WorldDoors(()=>doorNow);byte[] N(int v)=>EoWire.Number(v,1);
        doors.Apply([36,213,..N(2),..N(3)]);var open=doors.Snapshot();
        Check(ReferenceEquals(open,doors.Snapshot()) && doors.NextVisualChangeMilliseconds==4000,"open door snapshot reused until its deadline");
        doorNow=4000;var shut=doors.Snapshot();Check(shut.Count==0 && open.Contains((2,3)) && doors.NextVisualChangeMilliseconds is null,"expired door snapshot is immutable and closes on time");
        doors.Apply([21,213,..N(2),..N(3),..N(1)]);Check(doors.Snapshot().Contains((2,3)) && doors.NextVisualChangeMilliseconds is null,"persistent door does not invent an expiry");
        // Exact pre-change pixel reference, including fractional scales and clipped/overlapping lights.
        var random=new Random(746);var brightMap=map with {LightMode=1,BrightLight=221,AmbientLight=90};
        for(var sample=0;sample<160;sample++)
        {
            var width=sample%2==0?97:98;var height=sample%3==0?121:122;var bytes=new byte[width*height*4];random.NextBytes(bytes);
            var actual=new Raster(width,height,(byte[])bytes.Clone());var expected=new Raster(width,height,bytes);
            var scale=new[]{.125,.3,.5,1,1.25,2.5,4.0}[sample%7];var sources=Enumerable.Range(0,6).Select(_=>(random.Next(-200,300),random.Next(-200,300))).ToArray();
            var current=brightMap with {BrightLight=random.Next(1,255),AmbientLight=random.Next(1,254),EntityLightPercent=random.Next(0,151)};
            WorldLighting.Apply(actual,current,null,sources,scale);ReferenceWorldLighting.Apply(expected,current,null,sources,scale);
            Check(actual.Rgba.SequenceEqual(expected.Rgba),$"exact lighting pixels at sample {sample}");
        }
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00368.emf")));
        var litMap=original with {LightMode=1,BrightLight=230,AmbientLight=60};var lights=Enumerable.Range(0,24).Select(i=>(90+i%6*35,100+i/6*70)).ToArray();
        var baseline=new List<double>();var optimized=new List<double>();
        for(var round=0;round<34;round++)foreach(var fast in round%2==0?new[]{false,true}:new[]{true,false})
        {
            var raster=new Raster(390,700,new byte[390*700*4]);raster.Rgba.AsSpan().Fill(193);var started=Stopwatch.GetTimestamp();
            if(fast)WorldLighting.Apply(raster,litMap,null,lights,1);else ReferenceWorldLighting.Apply(raster,litMap,null,lights,1);
            var elapsed=Stopwatch.GetElapsedTime(started).TotalMilliseconds;if(round>=4)(fast?optimized:baseline).Add(elapsed);
        }
        baseline.Sort();optimized.Sort();Console.WriteLine("Lighting paired offline Mac: "+JsonSerializer.Serialize(new {samples=30,beforeMedianMs=baseline[15],afterMedianMs=optimized[15],staticSceneDraws=stillDraws,comparisonRequests=10001}));
        return checks;
    }
    private static void MeasureCadence(WorldFrameInput input)
    {
        var cadence=new WorldFrameCadence(_=>0);
        var scene=input with {Npcs=Enumerable.Range(10,24).Select(id=>new WorldNpc(id,8,6,5,0)).ToArray()};
        const int samples=10000;
        for(var i=0;i<1000;i++)cadence.ShouldRender(scene,i*100,force:true);
        var bytes=GC.GetAllocatedBytesForCurrentThread();
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var i=1000;i<1000+samples;i++)cadence.ShouldRender(scene,i*100,force:true);
        var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(started);
        Console.WriteLine($"Cadence scheduling: {samples} frames, {GC.GetAllocatedBytesForCurrentThread()-bytes} bytes, {elapsed.TotalMilliseconds:F2} ms.");
    }

}

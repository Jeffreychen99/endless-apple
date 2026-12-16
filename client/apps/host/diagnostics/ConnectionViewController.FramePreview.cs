#if DEBUG || FRAME_PROFILE
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private async void ShowFramePipelinePreview()
    {
#if DEBUG
        NativeWorldImage.Verify();
#endif
        var root=ClientBundle.WorldAssets;
        var assets=ClientAssets.For(root).Store;
        var zoomStress=NSProcessInfo.ProcessInfo.Arguments.Contains("--zoom-atlantis");
        var map=WorldMapCache.LoadBundled(root,zoomStress?392:15);
        var actor=new WorldActor(1,"Preview",38,38,0,0,0,1,0,100,100,new int[9]);
        var walking=NSProcessInfo.ProcessInfo.Arguments.Contains("--walking-cadence-preview");
        (int X,int Y)? destination=null; (int X,int Y)? localStepOrigin=null;var pendingSteps=new List<(int X,int Y,int Direction,long Due)>();
        var steps=0;var peakPending=0;long lastSentAt=0;long lastInterval=0;
        var replies=new List<Task>();var holdHadStep=false;var holdHasPresentedStep=false;
        (int Direction,int Generation)? held=null;var holdGeneration=0;long? heldDue=null;
        var replyOption=NSProcessInfo.ProcessInfo.Arguments.SkipWhile(a=>a!="--walking-reply-ms").Skip(1).FirstOrDefault();
        var replyMilliseconds=replyOption is null?500:int.Parse(replyOption);
        if(replyMilliseconds is <0 or >2000)throw new ArgumentOutOfRangeException(nameof(replyMilliseconds));
        var stationary=new List<(long At,string Reason,int Pending,long SinceSent,long Interval,double X,double Y)>(256);
        var startupFrames=0;var boundaryFrames=0;var replyFrames=0;var sampleFrames=0;var staleFrames=0;
        long? lastFrameStep=null;
        var highRate=NSProcessInfo.ProcessInfo.Arguments.Contains("--high-rate-preview");
        var heldFrames=0;var frozenFrames=0;long lastHeldAt=0,maxHeldGap=0;ScenePosition? lastHeldPosition=null;
        var heldIntervals=new List<long>(2048);long medianHeldGap=0;
        Action? localFrameRequested=null;
        using var cancellation=new CancellationTokenSource();
        void SendStep(int direction)
        {
            if(!walking || pendingSteps.Count>=RechargedWorldState.PredictedMovementLimit)return;
            var origin=destination??(actor.X,actor.Y);localStepOrigin=origin;
            destination=(origin.Item1+(direction==3?1:direction==1?-1:0),origin.Item2+(direction==0?1:direction==2?-1:0));
            actor=actor with {Direction=direction};
            // Half-second synthetic replies exercise two sent local destinations
            // through the production input clock and renderer, without a login.
            var sentAt=Environment.TickCount64;lastInterval=lastSentAt==0?0:sentAt-lastSentAt;lastSentAt=sentAt;steps++;holdHadStep=true;
            var reply=(destination.Value.X,destination.Value.Y,direction,sentAt+replyMilliseconds);
            pendingSteps.Add(reply);replies.RemoveAll(t=>t.IsCompleted);replies.Add(ConfirmStep(reply));
            peakPending=Math.Max(peakPending,pendingSteps.Count);hud?.Update(actor,false);localFrameRequested?.Invoke();
#if DEBUG
            Console.WriteLine($"offline-walk sent {steps} interval {lastInterval}ms");
#endif
        }
        hud=new GameHudView(root,SendStep,()=>cancellation.Cancel()){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        var currentHud=hud;View.AddSubview(currentHud);currentHud.Update(actor,true);currentHud.UpdatePlayers([actor]);
        currentHud.MovementReleased+=()=>{holdHadStep=false;holdHasPresentedStep=false;held=null;heldDue=null;holdGeneration++;};
        void ArmHeld()
        {
            if(held is not {} next || next.Generation!=holdGeneration || hud?.MovementHeld!=true || pendingSteps.Count>=RechargedWorldState.PredictedMovementLimit)return;
            var due=lastSentAt+RechargedWorldState.LocalStepMilliseconds;
            if(Environment.TickCount64>=due){held=null;heldDue=null;SendStep(next.Direction);return;}
            if(heldDue==due)return;
            heldDue=due;replies.RemoveAll(t=>t.IsCompleted);replies.Add(ContinueHeld(due,next.Generation));
        }
        async Task ContinueHeld(long due,int generation)
        {
            try
            {
                await Task.Delay(Math.Max(1,(int)(due-Environment.TickCount64)),cancellation.Token);
                if(generation!=holdGeneration || cancellation.IsCancellationRequested)return;
                heldDue=null;ArmHeld();
            }
            catch(OperationCanceledException)when(cancellation.IsCancellationRequested){}
        }
        async Task ConfirmStep((int X,int Y,int Direction,long Due) reply)
        {
            try
            {
                // Reply delivery is independent of the raster loop, like the real receive path.
                await Task.Delay(Math.Max(1,(int)(reply.Due-Environment.TickCount64)),cancellation.Token);
                if(cancellation.IsCancellationRequested || !pendingSteps.Remove(reply))return;
                actor=actor with {X=reply.X,Y=reply.Y};
                destination=pendingSteps.Count>0?(pendingSteps[^1].X,pendingSteps[^1].Y):null;
                hud?.Update(actor,destination is null);ArmHeld();localFrameRequested?.Invoke();
            }
            catch(OperationCanceledException)when(cancellation.IsCancellationRequested){}
        }
        if(walking)
        {
            currentHud.MovementReady=()=>pendingSteps.Count<RechargedWorldState.PredictedMovementLimit && Environment.TickCount64-lastSentAt>=RechargedWorldState.LocalStepMilliseconds;
            currentHud.MovementSampled+=direction=>{held=(direction,holdGeneration);ArmHeld();};
            currentHud.FaceRequested+=direction=>{actor=actor with {Direction=direction};currentHud.Update(actor,destination is null);};
#if DEBUG
            currentHud.MovementReleased+=()=>Console.WriteLine($"offline-walk released after {steps} steps");
#endif
        }
        using var displayTrace=walking?new WalkingDisplayTrace(()=>currentHud.MovementHeld):null;
        var arguments=NSProcessInfo.ProcessInfo.Arguments;
#if FRAME_PROFILE
        const bool profiling=true;
#else
        var profiling=arguments.Contains("--frame-profile");
#endif
        // Offline profiling has a wall-time bound even if the external runner exits.
        if(profiling)cancellation.CancelAfter(TimeSpan.FromMinutes(10));
        using var keepAwake=profiling?new ScreenAwakeLease():null;
        var selected=arguments.SkipWhile(a=>a!="--profile-scenario").Skip(1).FirstOrDefault()??"Idle";
        if(!Enum.GetNames<WorldFrameScenarioKind>().Any(n=>n.Equals(selected,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Unknown offline profiling scenario.");
        var kind=Enum.Parse<WorldFrameScenarioKind>(selected,true);
        var artwork=new WorldArtwork(root,assets:assets);
#if MACCATALYST
        artwork.DesktopLifeEffects=true;artwork.DesktopEnvironmentEffects=true;
#endif
        var workload=profiling?new WorldFrameScenario(kind,artwork):null;
        using var profile=(profiling || zoomStress) && !arguments.Contains("--compare-frame-rate")?new FrameProfileRecorder(zoomStress?"AtlantisZoom":kind.ToString()):null;
        var frames=0;var clock=System.Diagnostics.Stopwatch.StartNew();
        var actorSnapshots=new SceneSnapshotCache<WorldActor>();
        var emptyDoors=System.Collections.Frozen.FrozenSet<(int,int)>.Empty;
        var effectCatalog=artwork.Effects;
        WorldNpc[] zoomNpcs=zoomStress?Enumerable.Range(0,24).Select(i=>new WorldNpc(100+i,438+i%3,30+i%8*3,32+i/8*4,0)).ToArray():[];
        using var worldDisplayPulse=arguments.Contains("--timer-frame-preview")?null:new WorldDisplayFramePulse(highRate?60:30);
        await using var presentation=new WorldSessionPresentation(new(root,artwork),artwork.Npcs.IdleStyle,
            input=>sceneActive && !cancellation.IsCancellationRequested && currentHud.MapViewRevision==input.ViewRevision,
            (input,frame,buffer,picking)=>
            {
                var start=System.Diagnostics.Stopwatch.GetTimestamp();var previous=currentHud.World.Image;
                currentHud.World.Image=NativeWorldImage.Create(buffer);previous?.Dispose();
                currentHud.PresentCamera(frame.Camera,map,input.Scale,input.Actors.Length,input.Npcs.Length);
                var assignment=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                profile?.Record(frame,assignment);displayTrace?.Assigned(frame.PlayerPosition,frame);
                if(currentHud.MovementHeld)
                {
                    var at=Environment.TickCount64;
                    if(lastHeldAt>0)
                    {
                        var gap=at-lastHeldAt;maxHeldGap=Math.Max(maxHeldGap,gap);
                        if(heldIntervals.Count<2048)heldIntervals.Add(gap);
                        if(frame.PlayerPosition==lastHeldPosition)
                        {
                            frozenFrames++;var reason="input-sample";
                            if(!holdHadStep || !holdHasPresentedStep){startupFrames++;reason="turn-startup";}
                            else if(input.LocalStepStartedMilliseconds!=lastFrameStep){boundaryFrames++;reason="new-step-boundary";}
                            else if(input.LocalStepStartedMilliseconds!=lastSentAt){staleFrames++;reason="older-in-flight-frame";}
                            else if(pendingSteps.Count>=RechargedWorldState.PredictedMovementLimit){replyFrames++;reason="reply-window";}
                            else sampleFrames++;
                            if(stationary.Count<256 && frame.PlayerPosition is {} pos)
                                stationary.Add((at,reason,pendingSteps.Count,at-lastSentAt,gap,pos.X,pos.Y));
                        }
                    }
                    if(holdHadStep && lastHeldPosition is not null && frame.PlayerPosition!=lastHeldPosition)holdHasPresentedStep=true;
                    heldFrames++;lastHeldAt=at;lastHeldPosition=frame.PlayerPosition;lastFrameStep=input.LocalStepStartedMilliseconds;
                }
                else if(lastHeldAt>0)
                {
                    // Aggregate only after release, outside the movement hot path.
                    medianHeldGap=heldIntervals.Count>0?heldIntervals.Order().ElementAt(heldIntervals.Count/2):0;
                    lastHeldAt=0;
                    if(arguments.Contains("--compare-frame-rate"))
                    {
                        var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WalkingTraces");Directory.CreateDirectory(directory);
                        File.WriteAllLines(Path.Combine(directory,$"walking-{replyMilliseconds}ms-{(highRate?60:30)}fps-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.tsv"),
                            new[]{"at\treason\tpending\tsinceSentMs\tframeIntervalMs\tx\ty"}.Concat(stationary.Select(x=>$"{x.At}\t{x.Reason}\t{x.Pending}\t{x.SinceSent}\t{x.Interval}\t{x.X:F4}\t{x.Y:F4}")));
                    }
                }
                currentHud.PresentWorldFeedback(frame,input,destination);
                currentHud.World.AccessibilityValue=$"Frames {++frames}; render {frame.RenderMilliseconds:F2}ms; assign {assignment:F2}ms; allocated {frame.AllocatedBytes}; raster {input.Width}x{input.Height}; zoom {input.Scale*320/input.Width:F2}"+
                    (walking?$"; steps {steps}; interval {lastInterval}ms; pending {pendingSteps.Count}; peak {peakPending}; held frames {heldFrames}; frozen frames {frozenFrames}; maximum held gap {maxHeldGap}ms; median held gap {medianHeldGap}ms; startup {startupFrames}; boundary {boundaryFrames}; reply-window {replyFrames}; input-sample {sampleFrames}; stale {staleFrames}; {displayTrace?.Summary}": "");
            },cancellation.Token,measureStages:profiling || zoomStress,effectDuration:id=>effectCatalog.Find(id)?.DurationMilliseconds,localFrameMilliseconds:highRate?16:33,display:worldDisplayPulse);
        if(displayTrace is not null)presentation.Rendering.WorkerReady=displayTrace.WorkerReady;
        void QueueFrame()
        {
            var size=currentHud.RenderSize;
            currentHud.UpdateOverview(map,[]);
            var input=new WorldFrameInput(map,1,currentHud.MapViewRevision,size.Width,size.Height,currentHud.RenderScale,
                actorSnapshots.Capture(new[]{actor}),zoomNpcs,[],emptyDoors,null,[],[],[],actor.Id,walking && currentHud.MovementHeld,destination,
                currentHud.InspectionCenter,currentHud.MapRenderView,currentHud.MapFollowsPlayer,(int)(clock.Elapsed.TotalSeconds*4)%4)
            {EntityCoverage=zoomStress?new(actor.X,actor.Y,18):null,AnimationClockMilliseconds=clock.ElapsedMilliseconds,LocalPrediction=walking,LocalStepStartedMilliseconds=lastSentAt>0?lastSentAt:null,MovementVia=pendingSteps.Count>1?(pendingSteps[0].X,pendingSteps[0].Y):localStepOrigin,
                MovementDirection=pendingSteps.Count>0?pendingSteps[^1].Direction:null};
            presentation.Queue(workload?.Capture(input,clock.Elapsed.TotalSeconds,Environment.TickCount64)??input,wakeLoop:false);
        }
        localFrameRequested=QueueFrame;
        var rendering=presentation.Rendering;
#if DEBUG
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-held-dash"))currentHud.VerifyHeldDashInput();
#endif
        resumeWorldPresentation=()=>presentation.Invalidate();
        currentHud.ViewportChanged+=()=>presentation.Invalidate();
        try
        {
            while(!cancellation.IsCancellationRequested)
            {
                profile?.SetActive(sceneActive);profile?.Flush(rendering);
                if(sceneActive)
                {
                    QueueFrame();
                }
                await presentation.WaitAsync(sceneActive,walking,cancellation.Token);
            }
        }
        catch(OperationCanceledException)when(cancellation.IsCancellationRequested){}
        finally
        {
            cancellation.Cancel();await Task.WhenAll(replies);resumeWorldPresentation=null;await presentation.DisposeAsync();profile?.Flush(rendering,force:true);currentHud.RemoveFromSuperview();currentHud.Dispose();if(ReferenceEquals(hud,currentHud))hud=null;ClientAssets.Release(root);
        }
    }
}
#endif

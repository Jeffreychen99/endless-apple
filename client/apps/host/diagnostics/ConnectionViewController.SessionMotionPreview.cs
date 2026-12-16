#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.Testing;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Real state/decoder/writer, D-pad and raster pipeline; synthetic peer only.
    // No credentials, account access or network connection.
    private async void ShowSessionMotionPreview()
    {
        var args=NSProcessInfo.ProcessInfo.Arguments;
        int Option(string key,int fallback)=>int.TryParse(args.SkipWhile(a=>a!=key).Skip(1).FirstOrDefault(),out var n)?n:fallback;
        var replyMs=Math.Clamp(Option("--motion-reply-ms",100),1,1000);
        var serviceMs=Math.Clamp(Option("--motion-service-ms",WorldMovementTiming.WalkMilliseconds),0,1000);
        var root=ClientBundle.WorldAssets;var artwork=new WorldArtwork(root);
        var map=WorldMapCache.LoadBundled(root,392);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(35));cancellation=stop;
        using var awake=new ScreenAwakeLease();using var peer=new OfflineSessionPeer();
        var state=new RechargedWorldState(42){PredictLocalMovement=true,DashCanStep=(_,_,_,_)=>true,
            SkillUseDefinition=_=>new(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000,TpCost=5}};
        var session=OfflineSessionFixture.Session(RechargedWireVersion.Current0458);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var events=new List<string>(512);var frames=new List<string>(2048);var replies=new List<Task>();long lastAckDue=0;var walks=0;var dashes=0;
        void Receive(byte[] body,int key)=>OfflineSessionFixture.SendCurrent(peer,body,key);
        Receive(OfflineSessionFixture.PlayerPacket(38,38,tp:100,maxTp:100),6);
        Receive(OfflineSessionFixture.EntryPacket(),6);
        Receive(OfflineSessionFixture.SkillsPacket(6),20);
        async Task Confirm(int x,int y,bool dash)
        {
            var due=Math.Max(Environment.TickCount64+replyMs,lastAckDue+serviceMs);lastAckDue=due;
            try
            {
                await Task.Delay((int)Math.Max(1,due-Environment.TickCount64),stop.Token);
                events.Add($"{clock.ElapsedMilliseconds}\tack\t{x}\t{y}\t{state.UnconfirmedMovementCount}\t{dash}");
                Receive(OfflineSessionFixture.PositionPacket(x,y),20);
            }
            catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        }
        peer.PacketWritten=body=>
        {
            events.Add($"{clock.ElapsedMilliseconds}\tpacket-{body[0]}-{body[1]}\t0\t0\t{state.UnconfirmedMovementCount}\tfalse");
            if(body[0]==18 && body[1]==31 && state.PendingMoveDestination is {} target)
            {
                walks++;events.Add($"{clock.ElapsedMilliseconds}\twalk\t{target.X}\t{target.Y}\t{state.UnconfirmedMovementCount}\tfalse");
                replies.Add(Confirm(target.X,target.Y,false));
            }
            if(body[0]==20 && body[1]==31 && state.PredictedDashPlayer is {} dashed)
            {
                dashes++;events.Add($"{clock.ElapsedMilliseconds}\tdash\t{dashed.X}\t{dashed.Y}\t{state.UnconfirmedMovementCount}\ttrue");
                replies.Add(Confirm(dashed.X,dashed.Y,true));
            }
        };
        var current=new GameHudView(root,d=>state.RequestMove(d),()=>stop.Cancel())
            {Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};hud=current;View.AddSubview(current);
        current.MovementReady=()=>state.CanRequestMovement;
        current.FaceRequested+=d=>state.RequestManualFace(d);
        current.MovementSampled+=state.MaintainHeldMovement;current.MovementReleased+=state.ReleaseManualMovement;
        using var pulse=new WorldDisplayFramePulse();using var owner=new WorldFramePresenter(current);
        await using var presentation=new WorldSessionPresentation(new(root,artwork),artwork.Npcs.IdleStyle,_=>!stop.IsCancellationRequested,
            (input,frame,buffer,picking)=>
            {
                owner.Present(input,frame,buffer,picking,state.PendingMoveDestination);
                if(frames.Count<2048 && frame.PlayerPosition is {} p)
                    frames.Add($"{clock.ElapsedMilliseconds}\t{p.X:F6}\t{p.Y:F6}\t{state.MovementPosition?.X}\t{state.MovementPosition?.Y}\t{state.UnconfirmedMovementCount}\t{state.LocalStepStartedMilliseconds}\t{state.DashPending}\t{frame.RenderMilliseconds:F3}\t{input.Width}\t{frame.Timings?.TerrainMilliseconds:F3}\t{frame.Timings?.WorldMilliseconds:F3}\t{frame.Timings?.LightingMilliseconds:F3}");
                current.World.AccessibilityValue=$"Session motion: {walks} walks; {dashes} dashes; {clock.ElapsedMilliseconds}ms";
            },stop.Token,measureStages:true,display:pulse);
        void Queue(bool wake=true)
        {
            if(!state.Entered || stop.IsCancellationRequested)return;
            current.Update(state.DisplayPlayer,state.CanRequestMovement);
            var scene=presentation.Snapshots.Capture(state,map);var size=current.RenderSize;
            presentation.Queue(new(map,state.SceneRevision,current.MapViewRevision,size.Width,size.Height,current.RenderScale,
                scene.Actors,scene.Npcs,scene.Items,scene.Doors,scene.Cutscene,scene.Effects,scene.PlayerEffects,scene.NpcEffects,42,
                current.MovementHeld,state.PendingMoveDestination,null,null,true,(int)(clock.ElapsedMilliseconds/250)%4)
                {LocalPrediction=true,LocalStepStartedMilliseconds=state.LocalStepStartedMilliseconds,MovementVia=state.PredictedMovementVia??state.LocalStepOrigin,MovementDirection=state.PredictedMovementDirection},wakeLoop:wake);
        }
        var run=state.RunAsync(peer,session,new RechargedWelcome(1,392,0,0,164){SessionId=42},_=>Queue(),stop.Token,(_,_)=>true,canPredictMovement:(_,_)=>true);
        try
        {
            while(!state.Entered || state.Skills is null)await Task.Delay(10,stop.Token);
            await Task.Delay(1000,stop.Token);
            if(args.Contains("--motion-minimum-zoom"))current.PreviewMovementZoom(WorldZoom.Minimum);
            current.PreviewMovementHold(3);
            var started=clock.ElapsedMilliseconds;var dash1=false;var dash2=false;var turned=false;
            while(clock.ElapsedMilliseconds-started<26000)
            {
                var elapsed=clock.ElapsedMilliseconds-started;
                if(run.IsCompleted)run.GetAwaiter().GetResult();
                if(elapsed%1000<40)events.Add($"{clock.ElapsedMilliseconds}\tready-{state.CanRequestMovement}-{current.MovementHeld}-{state.Player?.Sitting}-{state.Player?.Hp}\t0\t0\t{state.UnconfirmedMovementCount}\tfalse");
                if(elapsed>=5000 && !dash1){dash1=true;events.Add($"{clock.ElapsedMilliseconds}\tpress-dash\t0\t0\t0\t{state.RequestSkill(6)}");}
                if(elapsed>=13000 && !turned){turned=true;current.PreviewMovementHold(1);}
                if(elapsed>=19000 && !dash2){dash2=true;events.Add($"{clock.ElapsedMilliseconds}\tpress-dash\t0\t0\t0\t{state.RequestSkill(6)}");}
                Queue(false);await presentation.WaitAsync(true,true,stop.Token);
            }
            current.PreviewMovementHold(null);await Task.Delay(750,stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        catch(Exception failure){events.Add($"{clock.ElapsedMilliseconds}\tfailed-{failure.GetType().Name}-{failure.Message.Replace('\t',' ')}\t0\t0\t0\tfalse");}
        finally
        {
            current.PreviewMovementHold(null);stop.Cancel();try{await run;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}
            await Task.WhenAll(replies);await presentation.DisposeAsync();
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MotionProfiles");Directory.CreateDirectory(dir);
            var name=$"session-{replyMs}-{serviceMs}-{DateTime.UtcNow:yyyyMMdd-HHmmss}";
            File.WriteAllLines(Path.Combine(dir,name+"-events.tsv"),new[]{"elapsedMs\tevent\tx\ty\tpending\tdash"}.Concat(events));
            File.WriteAllLines(Path.Combine(dir,name+"-frames.tsv"),new[]{"elapsedMs\tx\ty\ttargetX\ttargetY\tpending\tsentAtMs\tdashPending\trenderMs\twidth\tterrainMs\tworldMs\tlightingMs"}.Concat(frames));
            current.World.AccessibilityValue=$"Session motion complete: {walks} walks; {dashes} dashes";cancellation=null;
        }
        // Leave a bounded window to retrieve results/start the next offline run
        // without iOS locking immediately after a completed diagnostic.
        await Task.Delay(TimeSpan.FromMinutes(2));
    }
}
#endif

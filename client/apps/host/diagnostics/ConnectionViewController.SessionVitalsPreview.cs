#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.Testing;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Real frame decoding/state/HUD/render paths, with an in-memory peer only. No account or socket access.
    private async void ShowSessionVitalsPreview()
    {
        var root=ClientBundle.WorldAssets;var assets=ClientAssets.For(root).Store;
        var map=WorldMapCache.LoadBundled(root,368);var node=map.Resources.FirstOrDefault() ?? new MapResource(0,map.Width/2,map.Height/2,0){Capacity=1};
        using var lifetime=new CancellationTokenSource();cancellation=lifetime;
        using var peer=new OfflineSessionPeer();
        await using var receive=new WorldReceivePumpStream(peer,lifetime.Token);
        var state=new RechargedWorldState(42){PipelineTimings=new()};
        var burst=NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-display-burst");
        var session=OfflineSessionFixture.Session(RechargedWireVersion.Legacy0457);
        var current=new GameHudView(root,_=>{},()=>lifetime.Cancel()){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        hud=current;View.AddSubview(current);
        using var frameOwner=new WorldFramePresenter(current,state.PipelineTimings);
        using var profile=new VitalsPresentationProfiler();
        var previousIdleTimer=UIApplication.SharedApplication.IdleTimerDisabled;
        using var awake=new ScreenAwakeLease();
        if(!UIApplication.SharedApplication.IdleTimerDisabled)throw new InvalidOperationException("Gameplay screen did not stay awake.");
        var transfers=new WorldTransferController(state,current,assets.Npcs,_=>null);
        var presenter=new WorldHudPresenter(state,current,assets.Classes,assets.Npcs,transfers.UpdateListings);
        var artwork=new WorldArtwork(root,assets:assets);
        await using var presentation=new WorldSessionPresentation(new(root,artwork),assets.Npcs.IdleStyle,
            _=>sceneActive && !lifetime.IsCancellationRequested,
            (input,frame,buffer,picking)=>frameOwner.Present(input,frame,buffer,picking,null),lifetime.Token);
        var clock=System.Diagnostics.Stopwatch.StartNew();var sent=0;var sampling=false;
        void Queue()
        {
            if(!sceneActive)return;
            var scene=presentation.Snapshots.Capture(state,map);var size=current.RenderSize;
            presentation.Queue(new(map,state.SceneRevision,current.MapViewRevision,size.Width,size.Height,current.RenderScale,
                scene.Actors,scene.Npcs,scene.Items,scene.Doors,scene.Cutscene,scene.Effects,scene.PlayerEffects,scene.NpcEffects,42,
                false,null,null,null,true,(int)(clock.ElapsedMilliseconds/250)%4){PipelineTimingId=state.PipelineTimings.Latest});
        }
        var notifications=0;var panelRefreshes=0;var described=false;
        using var displayRefresh=new WorldDisplayRefresh(()=>
        {
            presenter.UpdatePanels(map,presentation.Snapshots.Capture(state,map));
            panelRefreshes++;state.PipelineTimings.PanelsUpdated(state.PipelineTimings.Latest);Describe();
        });
        void Describe()
        {
            if(profile.CompletedSamples>=20)
            {
                awake.Dispose();
                if(UIApplication.SharedApplication.IdleTimerDisabled!=previousIdleTimer)throw new InvalidOperationException("Gameplay exit did not restore auto-lock.");
                var report=state.PipelineTimings.Snapshot();
                var valid=report.Samples.Any(s=>s.Vitals is not null && s.Panels is not null) && report.NativePresentations>0;
                var result=burst?$"Burst coalescing {(valid && notifications>panelRefreshes?"passed":"pending")} · {notifications} notifications / {panelRefreshes} panel refreshes":"20 receive-to-display samples · idle timer restored";
                current.SetVitalsPreviewDiagnostics(result);
                if(!described && valid){described=true;WorldPipelineProfile.Save(report);}
            }
        }
        void Present(RechargedWorldState world)
        {
            notifications++;
            var changed=current.UpdateVitals(world.DisplayPlayer);profile.Presented(sampling && changed,world.PipelineTimings?.LatestSample);
            if(changed)world.PipelineTimings?.VitalsUpdated(world.PipelineTimings.Latest);
            presenter.UpdateImmediate(map,presentation.Snapshots.Capture(world,map));displayRefresh.Request();Queue();Describe();
        }
        session.FrameReceived+=profile.FrameReceived;session.PacketReceived+=profile.PacketDecoded;
        resumeWorldPresentation=Queue;
        peer.Send(OfflineSessionFixture.PlayerPacket(node.X+1,node.Y,tp:100,maxTp:100));
        peer.Send(OfflineSessionFixture.EntryPacket());
        var pulses=Pulse();
        try
        {
            await state.RunAsync(receive,session,new RechargedWelcome(1,368,1,2,100){SessionId=42,Stamina=100,MaxStamina=100},Present,lifetime.Token);
        }
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        finally
        {
            displayRefresh.Dispose();
            lifetime.Cancel();session.FrameReceived-=profile.FrameReceived;session.PacketReceived-=profile.PacketDecoded;
            resumeWorldPresentation=null;stopWorldIntent=null;
            try{await pulses;}finally{await presentation.DisposeAsync();}
            frameOwner.Dispose();awake.Dispose();current.RemoveFromSuperview();current.Dispose();
            if(ReferenceEquals(hud,current))hud=null;
            cancellation=null;ClientAssets.Release(root);
        }
        async Task Pulse()
        {
            try
            {
                using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(250));
                while(await timer.WaitForNextTickAsync(lifetime.Token))
                {
                    // Never leave the phone awake if a diagnostic stalls or a background transition discards a sample.
                    if(clock.ElapsedMilliseconds>=60000 && profile.CompletedSamples<20){lifetime.Cancel();return;}
                    if(sceneActive && state.Entered && clock.ElapsedMilliseconds>=2000 && profile.CompletedSamples<20 && sent<40)
                    {
                        sampling=true;
                        for(var n=0;n<(burst?12:1);n++)
                        {
                            var hp=new[]{75,25,0,100}[sent++%4];
                            peer.Send([21,232,..EoWire.Number(hp,3),..EoWire.Number(hp,3),..EoWire.Number(hp,2)],20);
                        }
                    }
                    Queue();Describe();
                }
            }
            catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        }
    }
}
#endif

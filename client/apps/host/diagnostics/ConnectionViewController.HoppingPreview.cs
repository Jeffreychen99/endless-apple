#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Real current-map artwork and the production renderer, with synthetic actors
    // and no session/socket. Optional frozen phases make native visual review repeatable.
    private async void ShowHoppingPreview()
    {
        var root=ClientBundle.WorldAssets;
        var map=WorldMapCache.LoadBundled(root,18);
        var art=new WorldArtwork(root,assets:ClientAssets.For(root).Store);
        var actor=new WorldActor(1,"Preview",23,6,3,0,0,1,0,100,100,new int[9]);
        var motion=new WorldMotion();motion.SetLocalIntent(1,true,0);motion.Update([(false,1,22,6)],0);
        motion.Update([(false,1,22,6)],1,(23,6));
        var args=NSProcessInfo.ProcessInfo.Arguments;
        var frozen=args.Contains("--hop-start")?0:args.Contains("--hop-apex")?.5:args.Contains("--hop-land")?1:(double?)null;
        using var cancellation=new CancellationTokenSource();
        hud=new GameHudView(root,_=>{},()=>cancellation.Cancel()){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        var currentHud=hud;View.AddSubview(currentHud);currentHud.Update(actor,true);currentHud.UpdatePlayers([actor]);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        (double Phase,int Width,int Height,double Scale,long Revision)? presented=null;
        try
        {
            while(!cancellation.IsCancellationRequested)
            {
                if(sceneActive)
                {
                    var phase=frozen??Math.Min(1,(clock.Elapsed.TotalSeconds%1.2)/.5);
                    var seconds=1+phase*WorldMovementTiming.WalkSeconds;
                    var position=motion.Position(false,actor.Id,seconds);var size=currentHud.RenderSize;
                    var frame=(phase,size.Width,size.Height,currentHud.RenderScale,currentHud.MapViewRevision);
                    if(presented==frame){await Task.Delay(33,cancellation.Token);continue;}
                    var camera=new WorldCamera(position.X,position.Y,size.Width,size.Height);
                    currentHud.UpdateOverview(map,[]);
                    var raster=WorldRenderer.Render(map,root,[actor],camera,art,motion:motion,seconds:seconds,scale:currentHud.RenderScale);
                    var previous=currentHud.World.Image;currentHud.World.Image=NativeWorldImage.Create(raster);previous?.Dispose();
                    currentHud.PresentCamera(camera,map,currentHud.RenderScale,1,0);
                    currentHud.World.AccessibilityValue=$"Offline hop; phase {phase:F2}; height {CharacterHop.Height(map,motion,actor,seconds,Environment.TickCount64)}";
                    presented=frame;
                }
                await Task.Delay(33,cancellation.Token);
            }
        }
        catch(OperationCanceledException)when(cancellation.IsCancellationRequested){}
        finally{currentHud.RemoveFromSuperview();currentHud.Dispose();if(ReferenceEquals(hud,currentHud))hud=null;ClientAssets.Release(root);}
    }
}
#endif

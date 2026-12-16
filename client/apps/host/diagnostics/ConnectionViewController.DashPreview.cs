#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private async void ShowDashPreview()
    {
        var root=ClientBundle.WorldAssets;
        var map=WorldMapCache.LoadBundled(root,18);
        var art=new WorldArtwork(root,assets:ClientAssets.For(root).Store);
        var worker=new WorldFrameRenderer(root,art);
        var actor=new WorldActor(1,"Preview",24,6,3,0,0,1,0,100,100,new int[9]){DashPresentation=new(22,6,24,6,1000)};
        using var cancellation=new CancellationTokenSource();
        hud=new GameHudView(root,_=>{},()=>cancellation.Cancel()){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        var currentHud=hud;View.AddSubview(currentHud);currentHud.Update(actor,true);currentHud.UpdatePlayers([actor]);
        var args=NSProcessInfo.ProcessInfo.Arguments;
        var frozen=args.Contains("--dash-start")?0:args.Contains("--dash-middle")?100:args.Contains("--dash-end")?200:(int?)null;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while(!cancellation.IsCancellationRequested)
            {
                if(sceneActive)
                {
                    var age=frozen??(int)(clock.ElapsedMilliseconds%1200);
                    var size=currentHud.RenderSize;
                    var input=new WorldFrameInput(map,1,0,size.Width,size.Height,currentHud.RenderScale,[actor],[],[],new HashSet<(int,int)>(),null,[],[],[],1,false,null,(23,6),null,false,0){PresentationMilliseconds=1000+age};
                    var raster=new Raster(size.Width,size.Height,new byte[size.Width*size.Height*4]);
                    var output=worker.Render(input,raster,new WorldPicking(),1+age/1000.0);
                    var previous=currentHud.World.Image;currentHud.World.Image=NativeWorldImage.Create(raster);previous?.Dispose();
                    currentHud.PresentCamera(output.Camera,map,currentHud.RenderScale,1,0);
                    currentHud.World.AccessibilityValue=$"Offline Dash; phase {Math.Min(1,age/200.0):F2}";
                }
                await Task.Delay(frozen is null?33:250,cancellation.Token);
            }
        }
        catch(OperationCanceledException)when(cancellation.IsCancellationRequested){}
        finally{currentHud.RemoveFromSuperview();currentHud.Dispose();if(ReferenceEquals(hud,currentHud))hud=null;ClientAssets.Release(root);}
    }
}
#endif

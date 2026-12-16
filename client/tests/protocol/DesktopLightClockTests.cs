using Endless.Apple.World;
using Endless.Apple.Protocol;
internal static class DesktopLightClockTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var day=new WorldMap("Daylight",8,8,0,layers){LightMode=4};var night=day with {LightPhase=2};
        var clock=new DesktopLightClock();
        Check(clock.Update(day,null,1000)==(255,255) && !clock.Animating,"initial daylight snapshot");
        Check(clock.Update(night,null,1050)==(255,255) && clock.Animating && clock.EmitterPhase==0,"new daylight target does not jump");
        Check(clock.Update(night,null,1099)==(255,255),"display rate does not speed up daylight");
        Check(clock.Update(night,null,1100)==(254,254),"first global100ms tick");
        Check(clock.Update(night,null,2000)==(245,245),"skipped draws retain elapsed daylight ticks");
        Check(clock.Update(night,null,14000)==(180,125) && !clock.Animating && clock.EmitterPhase==2,"independent channels stop at their targets");
        Check(clock.Update(day,null,14050)==(180,125),"reverse transition starts at current field");
        Check(clock.Update(day,null,14100)==(181,126),"reverse transition advances once");
        var direct=night with {ServerLight=new ServerMapLight(40,90,100,false)};
        Check(clock.Update(direct,null,14101)==(90,40) && !clock.Animating,"explicit server overrides remain immediate");
        Check(clock.Update(night with {Layers=(IReadOnlyList<MapTile>[])layers.Clone()},null,14102)==(180,125),"map replacement cannot inherit an old fade");
        var fixedNight=new DesktopLightClock();fixedNight.Update(day with {LightMode=3},null,0);
        Check(fixedNight.EmitterPhase==3,"fixed-dark map preserves its distinct emitter selector");
        var twilight=new DesktopLightClock();twilight.Update(day with {LightPhase=3},null,0);
        Check(twilight.EmitterPhase==1,"both twilight daylight selectors normalize to emitter phase one");
        var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        art.LightClock.Update(day,null,1000);Check(art.AnimationInterval(day)==int.MaxValue,"settled daylight can sleep");
        art.LightClock.Update(night,null,1001);Check(art.AnimationInterval(night)==100,"daylight fade keeps the renderer awake");
        art.LightClock.Update(night,null,20000);Check(art.AnimationInterval(night)==int.MaxValue,"completed daylight fade releases its deadline");
        var reference=new Raster(1,1,[200,150,100,255]);
        WorldLighting.Apply(reference,night,null,[],1,(254,254));
        Check(reference.Rgba.SequenceEqual(new byte[]{198,148,99,255}),"displayed field reaches the actual pixel compositor");
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            var bank=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf"))) with {LightMode=4,LightPhase=0,ServerLight=null,BrightLight=0,AmbientLight=0};
            var dark=bank with {LightPhase=2};var renderArt=new WorldArtwork(root){DesktopEnvironmentEffects=true};
            var camera=new WorldCamera(9,8,390,500);
            var before=WorldRenderer.Render(bank,root,camera:camera,artwork:renderArt,presentationMilliseconds:1000);
            WorldRenderer.Render(dark,root,camera:camera,artwork:renderArt,presentationMilliseconds:1050);
            var middle=WorldRenderer.Render(dark,root,camera:camera,artwork:renderArt,presentationMilliseconds:7000);
            var after=WorldRenderer.Render(dark,root,camera:camera,artwork:renderArt,presentationMilliseconds:14000);
            if(before.Rgba.AsSpan().SequenceEqual(middle.Rgba) || middle.Rgba.AsSpan().SequenceEqual(after.Rgba))throw new Exception("Daylight visual fixture did not retain distinct transition stages");
            File.WriteAllBytes(Path.Combine(previews,"daylight-before.png"),WorldRenderer.Png(before));
            File.WriteAllBytes(Path.Combine(previews,"daylight-middle.png"),WorldRenderer.Png(middle));
            File.WriteAllBytes(Path.Combine(previews,"daylight-after.png"),WorldRenderer.Png(after));
        }
        return checks;
    }
}

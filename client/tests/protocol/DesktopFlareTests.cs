using Endless.Apple.World;
using Endless.Apple.Protocol;
internal static class DesktopFlareTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        foreach(var size in Enumerable.Range(1,255))
        {
            var width=size<=10?size*10:100+(size-10)*150/40;
            Check(DesktopEffectEmission.UnclampedDiameter(size)==width,"flare width preserves the uncapped native mapping");
            foreach(var strength in new byte[]{0,1,37,100,255})
            {
                var actual=new byte[width];var random=new DesktopEffectRandom(12345);
                DesktopFlareSpan.Prepare(actual,strength,ref random);
                ulong seed=12345;var half=width/2;
                for(var x=0;x<width;x++)
                {
                    seed=unchecked(seed*0x15a00004e35UL+1);var skip=((seed>>32)&0x7fffffff)%3==0;
                    var amount=(int)((int)(strength*2.5)*(double)((float)(half-Math.Abs(half-x))/half));
                    var expected=Math.Abs(half-x)<10 || skip || amount<=0 || amount>=255?0:amount;
                    Check(actual[x]==expected,"native scanline profile, central gap, random holes and endpoint exclusion");
                }
            }
        }
        for(var distance=0;distance<=20;distance++)
        {
            var expected=distance<5?(byte)(int)(37*(double)(float)(1-distance*.2)): (byte)37;
            Check(DesktopFlareSpan.Strength(37,distance)==expected,"distance fades only within five tiles");
        }
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var effect=new MapAmbientEffect(10,10,22,0,20,37,0,16,0,0,0,0,0,0,0,0,0);
        var map=original with{AmbientEffects=[effect],LightMode=0};var bare=map with{AmbientEffects=[]};
        var actor=new WorldActor(7,"Synthetic",10,10,0,0,0,1,0,100,100,new int[9]);
        var camera=new WorldCamera(10,10,240,180);
        var reference=SceneCompositor.Render(bare,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var image=SceneCompositor.Render(map,root,actors:[actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0,localPlayerId:7);
        // Include the actor in both sides; it is independently depth-composited.
        reference=SceneCompositor.Render(bare,root,actors:[actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var alpha=new byte[137];var rng=new DesktopEffectRandom(0);DesktopFlareSpan.Prepare(alpha,37,ref rng);
        DesktopFlareSpan.Blend(reference,48,91,alpha,255,255,255,1);
        Check(image.Rgba.AsSpan().SequenceEqual(reference.Rgba),"native flare anchor and post-lighting composition");
        foreach(var test in new[]{(Id:(int?)null,Actor:actor),(Id:(int?)7,Actor:actor with{X=31})})
        {
            var baseline=SceneCompositor.Render(bare,root,actors:[test.Actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
            var hidden=SceneCompositor.Render(map,root,actors:[test.Actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0,localPlayerId:test.Id);
            Check(hidden.Rgba.AsSpan().SequenceEqual(baseline.Rgba),"unknown or distant local player does not borrow camera or another actor position");
        }
        var layer=new DesktopMapEffects();layer.PreparePlayers(map,[actor],null,0,0,7);
        var target=new Raster(240,180,new byte[240*180*4]);layer.Draw(target,map,camera,0,false,1,0,false);
        for(var i=0;i<100;i++)layer.Draw(target,map,camera,0,false,1,i*100,false);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)layer.Draw(target,map,camera,0,false,1,i*100,false);
        var delta=GC.GetAllocatedBytesForCurrentThread()-allocated;Check(delta==0,$"native flare frames reuse a bounded span: {delta}");
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-flare-native.png"),WorldRenderer.Png(image));}
        return checks;
    }
}

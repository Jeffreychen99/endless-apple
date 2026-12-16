using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class DesktopColumnTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var tables=DesktopColumnTextures.Load(root)??throw new Exception("Generate official desktop column textures before this suite.");
        Check(tables.For(50)==tables.For(51),"kinds50 and51 share the same original texture");
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var camera=new WorldCamera(10,10,320,240);var actor=new WorldActor(7,"Synthetic",10,10,0,0,0,1,0,100,100,new int[9]);
        var collage=previews is null?null:new Raster(1280,480,new byte[1280*480*4]);var index=0;
        foreach(var (kind,width,height,left,top) in new[]{(30,125,186,95,-36),(32,184,189,64,28),(33,184,189,64,28),
            (45,18,148,147,-30),(50,20,120,146,-2),(51,20,120,146,-2),(52,20,120,146,-2),(53,20,120,146,-2)})
        {
            var mask=tables.For(kind);Check(mask.Width==width && mask.Height==height,"original shader dimensions");
            var source=mask.Pixels.Span;var scrolling=kind>=45;
            foreach(var strength in new byte[]{1,37,100,255})foreach(var fraction in new[]{0,.25,.75,1})
            {
                var phase=scrolling?height-1:0;var alpha=new byte[source.Length];var expected=new byte[source.Length];
                var random=new DesktopEffectRandom(12345);ulong seed=12345;
                DesktopColumnTextures.Prepare(mask,alpha,kind,strength,phase,fraction,ref random);
                for(var i=0;i<expected.Length;i++)
                {
                    var row=i/width;var amount=(int)(source[(i+phase*width)%source.Length]*(double)(float)(strength/100.0));
                    seed=unchecked(seed*0x15a00004e35UL+1);var sample=(seed>>32)&0x7fffffffu;
                    if(scrolling)
                    {
                        if(row<20)amount=(int)(.05*row*amount);
                        if(sample%5==0)amount=amount*3/5;
                    }
                    else
                    {
                        if(sample%10==0)amount=amount*8/9;
                        amount=(int)(amount-.05*fraction*amount);
                    }
                    expected[i]=amount is >0 and <255?(byte)amount:(byte)0;
                }
                Check(alpha.AsSpan().SequenceEqual(expected),"wrapped scrolling, edge taper and native flicker/pulse");
            }
            var effect=new MapAmbientEffect(10,10,kind,0,10,80,0,16,0,0,0,0,0,0,0,0,0);
            var map=original with{AmbientEffects=[effect],LightMode=0};
            var scene=SceneCompositor.Render(map,root,actors:[actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0,localPlayerId:7);
            var reference=SceneCompositor.Render(map with{AmbientEffects=[]},root,actors:[actor],camera:camera,
                artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
            var plane=new byte[width*height];var rng=new DesktopEffectRandom(0);
            var intensity=DesktopEffectEmission.DistanceStrength(80,0,true,rng.Next());
            DesktopColumnTextures.Prepare(mask,plane,kind,intensity,scrolling?2:0,.75,ref rng);
            DesktopEffectPlane.Blend(reference,left,top,width,height,plane,255,255,255,1);
            if(kind is 45 or 50)
            {
                var splash=new DesktopColumnSplash(kind==50);splash.Advance(width,height,0,ref rng);
                splash.Draw(reference,new WorldArtwork(root).Archive(3).Bitmap(13),left,top,1);
            }
            Check(scene.Rgba.AsSpan().SequenceEqual(reference.Rgba),"native textured effect reaches the clipped original anchor");
            if(collage is not null)
                for(var y=0;y<240;y++)scene.Rgba.AsSpan(y*320*4,320*4).CopyTo(collage.Rgba.AsSpan(((index/4*240+y)*1280+index%4*320)*4));
            index++;
        }
        var clock=new DesktopColumnClock(0);clock.Reset();
        Check(clock.Advance(0,120)==2 && clock.Advance(16,120)==2 && clock.Advance(100,120)==4,"original scroll advances once per painted tick");
        for(var i=2;i<60;i++)clock.Advance(i*100,120);
        Check(clock.Advance(5900,120)==0 && clock.Advance(6000,120)==2,"column phase wraps at native texture height");
        if(collage is not null){Directory.CreateDirectory(previews!);File.WriteAllBytes(Path.Combine(previews!,"map-textured-columns.png"),WorldRenderer.Png(collage));}
        return checks;
    }
}

using Endless.Apple.World;
internal static class DesktopNoiseTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var texture=DesktopNoiseTexture.Load(root)??throw new Exception("Generate official desktop shader data before this asset suite.");
        var raw=File.ReadAllBytes(Path.Combine(root,"data/meta/recharged-shaders.bin"));
        Check(texture.At(0,240,true)==0 && texture.At(0,10000,false)==0,"undefined Windows texture overreads are safely transparent");
        foreach(var kind in new[]{60,61,62})foreach(var phase in new[]{0,123,239})foreach(var strength in new[]{1,37,100,255})
        {
            var vertical=kind!=60;var width=vertical?20:240;var height=vertical?240:20;
            var alpha=new byte[width*height];var random=new DesktopEffectRandom(12345);
            DesktopNoisePlane.Prepare(texture,alpha,kind,strength,phase,73,ref random);
            ulong seed=12345;var expected=new byte[alpha.Length];var scaled=kind==60?(byte)strength:unchecked((byte)(int)(.01*73*strength));
            var factor=(float)(scaled/100.0);
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)
            {
                seed=unchecked(seed*0x15a00004e35UL+1);var shift=(int)(((seed>>32)&0x7fffffff)%20)+phase+(vertical?y:x);
                if(shift>=240)shift-=240;
                var offset=vertical?x*240+shift:y*240+shift;
                var value=(!vertical || shift<240) && offset<raw.Length-8?(int)(raw[8+offset]*(double)factor):0;
                var edge=vertical?y:x;
                if(edge<20)value=(int)(value*.05*edge);
                if(vertical && edge>220)value=(int)(value*.05*(240-edge));
                expected[y*width+x]=value is >0 and <255?(byte)value:(byte)0;
            }
            Check(alpha.AsSpan().SequenceEqual(expected),"original texture, native transpose, bounded spill and edge fades");
        }
        foreach(var kind in new[]{60,61,62})
        {
            var state=new DesktopNoiseState(kind);var alpha=new byte[4800];var repeat=new byte[4800];
            var random=new DesktopEffectRandom(12345);state.Prepare(texture,alpha,37,0,1,ref random);
            random=new DesktopEffectRandom(98765);state.Prepare(texture,repeat,37,16,1,ref random);
            Check(alpha.AsSpan().SequenceEqual(repeat),"fast movement redraw does not advance noise or replace its random sample");
            for(var i=1;i<120;i++){random=new((ulong)i);state.Prepare(texture,alpha,37,i*100,1,ref random);}
            Check(alpha.Any(static v=>v!=0),"native noise eventually reaches a visible intensity");
            state.Reset();random=new(12345);state.Prepare(texture,repeat,37,0,1,ref random);
            var fresh=new DesktopNoiseState(kind);random=new(12345);fresh.Prepare(texture,alpha,37,0,1,ref random);
            Check(alpha.AsSpan().SequenceEqual(repeat),"map reset reproduces native noise initial state");
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<100;i++){random=new((ulong)i);state.Prepare(texture,alpha,37,i*100,1,ref random);}
            Check(GC.GetAllocatedBytesForCurrentThread()==before,"native noise preparation allocates nothing after setup");
        }
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var camera=new WorldCamera(10,10,240,180);
        foreach(var kind in new[]{60,61,62})
        {
            var emitter=new MapAmbientEffect(10,10,kind,0,10,80,0,16,0,0,0,0,0,0,0,0,0);
            var map=original with{AmbientEffects=[emitter]};var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
            Raster? scene=null;
            for(var i=0;i<80;i++)scene=SceneCompositor.Render(map,root,camera:camera,artwork:art,presentationMilliseconds:i*100);
            if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,$"map-noise-{kind}.png"),WorldRenderer.Png(scene!));}
            var repeat=SceneCompositor.Render(map,root,camera:camera,artwork:art,presentationMilliseconds:7916);
            Check(scene!.Rgba.AsSpan().SequenceEqual(repeat.Rgba),"composed noise stays stable between environment ticks");
        }
        return checks;
    }
}

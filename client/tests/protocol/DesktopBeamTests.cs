using Endless.Apple.World;
using Endless.Apple.Protocol;
internal static class DesktopBeamTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var texture=DesktopBeamTexture.Load(root)??throw new Exception("Generate the original desktop beam texture before this asset suite.");
        var bytes=File.ReadAllBytes(Path.Combine(root,"data/meta/recharged-beams.bin"));
        foreach(var rotated in new[]{false,true})foreach(var strength in new byte[]{0,1,37,100,255})
        {
            var (width,height)=DesktopBeamTexture.Size(rotated);var alpha=new byte[width*height];var expected=new byte[alpha.Length];
            var random=new DesktopEffectRandom(12345);texture.Prepare(alpha,strength,rotated,ref random);
            ulong seed=12345;var multiplier=(float)(strength/100.0);
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)
            {
                var source=rotated?211*x+y:211*y+x;var value=(int)(bytes[8+source]*(double)multiplier);
                seed=unchecked(seed*0x15a00004e35UL+1);
                if(((seed>>32)&0x7fffffff)%5==0)value=value*3/5;
                expected[y*width+x]=value is >0 and <255?(byte)value:(byte)0;
            }
            Check(alpha.AsSpan().SequenceEqual(expected),"native beam texture, cropped transpose and one-in-five dimming");
            var before=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<10;i++)texture.Prepare(alpha,strength,rotated,ref random);
            Check(GC.GetAllocatedBytesForCurrentThread()==before,"prepared native beam plane does not allocate");
        }
        for(var distance=0;distance<=20;distance++)foreach(var strength in new[]{1,37,100,255})
        {
            var expected=unchecked((byte)(int)(unchecked((byte)(strength+2))*(double)(float)(1-distance/20.0)));
            Check(DesktopEffectEmission.DistanceStrength(strength,distance,true,1)==expected,"beam distance strength preserves intermediate float and byte wrapping");
        }
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var actor=new WorldActor(7,"Synthetic",10,10,0,0,0,1,0,100,100,new int[9]);var camera=new WorldCamera(10,10,320,240);
        foreach(var kind in new[]{40,41})foreach(var scale in new[]{1.0,.75})
        {
            var emitter=new MapAmbientEffect(10,10,kind,0,10,80,0,16,0,0,0,0,0,0,0,0,0);
            var map=original with{AmbientEffects=[emitter],LightMode=0};var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
            var scene=SceneCompositor.Render(map,root,actors:[actor],camera:camera,artwork:art,scale:scale,presentationMilliseconds:0,localPlayerId:7);
            var baseline=SceneCompositor.Render(map with{AmbientEffects=[]},root,actors:[actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},scale:scale,presentationMilliseconds:0);
            var rotated=kind==41;var (width,height)=DesktopBeamTexture.Size(rotated);var alpha=new byte[width*height];var random=new DesktopEffectRandom(0);
            texture.Prepare(alpha,DesktopEffectEmission.DistanceStrength(80,0,true,random.Next()),rotated,ref random);
            DesktopEffectPlane.Blend(baseline,160+(rotated?-8-width:73-width/2),120+(rotated?76:26)-height,width,height,alpha,255,255,255,scale);
            Check(scene.Rgba.AsSpan().SequenceEqual(baseline.Rgba),"beam reaches the original anchor, clipped/zoomed plane and post-lighting pass");
            if(previews is not null && scale==1){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,$"map-beam-{kind}.png"),WorldRenderer.Png(scene));}
        }
        return checks;
    }
}

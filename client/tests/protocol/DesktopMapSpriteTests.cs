using Endless.Apple.World;
internal static class DesktopMapSpriteTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var camera=new WorldCamera(10,10,480,480);var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var sheet=art.Archive(3).Bitmap(13);Check(sheet.Width==221 && sheet.Height==460,"native standalone emitter atlas identity");
        var baseMap=original with{AmbientEffects=[],LightMode=0};
        var bare=SceneCompositor.Render(baseMap,root,camera:camera,artwork:art,presentationMilliseconds:0);
        foreach(var kind in new[]{23,25})
        {
            var sprite=new DesktopMapSprite(kind,0);sprite.Reset();
            var renderer=new DesktopMapEffects(root,()=>sheet);
            var effect=new MapAmbientEffect(10,10,kind,0,10,200,0,16,0,0,0,0,0,0,0,0,0);
            var map=baseMap with{AmbientEffects=[effect]};var target=new Raster(480,480,new byte[bare.Rgba.Length]);
            var reference=new Raster(480,480,new byte[bare.Rgba.Length]);
            var lit=0;var resting=0;var trails=0;
            uint Sample(uint frame){var value=unchecked(frame*0x9e3779b9u);return value^(value>>16);}
            for(uint i=0;i<220;i++)
            {
                bare.Rgba.CopyTo(target.Rgba,0);bare.Rgba.CopyTo(reference.Rgba,0);
                var random=new DesktopEffectRandom(((ulong)i<<32)|Sample(i));
                var frame=sprite.Prepare(200,i*100L,ref random);
                var first=kind==23?146u:1u;
                if(i<first)Check(frame is null,"native initializer preserves the staggered wait");
                if(i==first)Check(frame is {Phase:0,Opacity:0},"native first active tick starts at phase zero");
                if(kind==23 && i==150)Check(frame is {Phase:40,Opacity:159},"original .02f fade truncates the extended product");
                if(kind==25 && i==67)Check(frame is {Phase:132,Trails:3},"falling sprite reaches the three-trail cap");
                if(frame is {} value)
                {
                    if(value.Trails>0)trails++;
                    var left=kind==23?306:174;var top=-68;
                    DesktopMapSprite.Draw(reference,sheet,kind,left,top,value,1);
                }
                else resting++;
                renderer.Draw(target,map,camera,0,false,1,i*100L,false);
                Check(target.Rgba.AsSpan().SequenceEqual(reference.Rgba),"standalone native sprite has the correct anchor, atlas cell, trails and blend");
                random=new DesktopEffectRandom(1);
                Check(sprite.Prepare(200,i*100L+16,ref random)==frame,"fast frame keeps exact sprite operands");
                if(!target.Rgba.AsSpan().SequenceEqual(bare.Rgba))
                {
                    lit++;
                    if((kind==23?lit==11:frame?.Phase==138) && previews is not null)
                    {Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,$"map-sprite-{kind}.png"),WorldRenderer.Png(target));}
                }
            }
            Check(lit>0 && resting>0 && (kind==23?trails==0:trails>0),"original states include visible art, pause and appropriate trails");
            var prior=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<300;i++)renderer.Draw(target,map,camera,0,false,1,22000+i*100,false);
            Check(GC.GetAllocatedBytesForCurrentThread()==prior,"atlas-backed sprite drawing reuses the original sheet and no hot allocations");
        }
        return checks;
    }
}

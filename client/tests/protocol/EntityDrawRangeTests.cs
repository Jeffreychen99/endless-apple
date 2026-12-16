using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Diagnostics;
internal static class EntityDrawRangeTests
{
    public static int Run(string root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Entity draw range: "+why);checks++;}
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00073.emf")));
        var actor=new WorldActor(42,"Fixture",28,19,0,0,0,1,0,540,540,new int[9]);
        var artwork=new WorldArtwork(root);var renderer=new WorldFrameRenderer(root,artwork);
        var input=new WorldFrameInput(map,1,0,800,960,.25,[actor],[new WorldNpc(17,667,28,21,0)],[],new HashSet<(int,int)>(),null,[],[],[],42,false,null,null,null,true,0){PresentationMilliseconds=1000};
        var baseline=new Raster(800,960,new byte[800*960*4]);var covered=new Raster(800,960,new byte[800*960*4]);
        var picking=new WorldPicking();renderer.Render(input,baseline,picking,0);
        var frame=renderer.Render(input with {EntityCoverage=new(28,19,18)},covered,picking,0);
        Check(baseline.Rgba.SequenceEqual(covered.Rgba),"entity-range metadata never tints or obscures terrain pixels");
        Check(frame.DistantEntitiesMayBeHidden,"zoomed-out viewport requests the quiet distance notice");
        var localRange=new WorldEntityDrawRange(28,19,18);
        Check(localRange.Contains(29,19) && !localRange.Contains(49,19),"entity distance budget is radial and keeps adjacent threats");
        var plain=WorldRenderer.Render(map,root,actors:[actor],camera:frame.Camera,artwork:artwork,scale:input.Scale);
        var terrain=WorldRenderer.Render(map,root,actors:[actor],camera:frame.Camera,artwork:artwork,scale:input.Scale,entityRange:localRange);
        Check(plain.Rgba.SequenceEqual(terrain.Rgba),"distance budget does not clip terrain or static scenery");
        var metrics=new WorldRenderMetrics();
        WorldRenderer.Render(map,root,actors:[actor],npcs:[new(17,667,29,19,0),new(18,667,49,19,0)],camera:frame.Camera,artwork:artwork,scale:input.Scale,entityRange:localRange,metrics:metrics);
        Check(metrics.SceneEntities==2 && metrics.CulledEntities==1,"nearby NPC draws while distant NPC is rejected before sprite composition");
        var nearbyFrame=covered.Rgba.ToArray();
        var retained=renderer.Render(input with {EntityCoverage=new(80,80,18)},covered,picking,0);
        Check(retained.PlayerPosition==frame.PlayerPosition && covered.Rgba.SequenceEqual(nearbyFrame),"old server coverage cannot move local draw range away from the player");
        // Moving-camera samples avoid relying on an already cached static terrain image.
        double Measure(bool restrict)
        {
            var elapsed=0.0;
            for(var i=0;i<7;i++)
            {
                var sample=input with {Inspection=(28+i*.1,19.0),EntityCoverage=restrict?new WorldEntityCoverage(28,19,18):null};
                var began=Stopwatch.GetTimestamp();renderer.Render(sample,covered,picking,0);
                if(i>=2)elapsed+=Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            }
            return elapsed/5;
        }
        var full=Measure(false);var bounded=Measure(true);
        Console.WriteLine($"Map73 zoomed-out moving-camera CPU: full {full:F2} ms/frame; near-entity drawing without haze {bounded:F2} ms/frame on this Mac, not phone FPS.");
        return checks;
    }
}

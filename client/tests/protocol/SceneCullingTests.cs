using System.Diagnostics;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SceneCullingTests
{
    private static (WorldMap Map,WorldArtwork Artwork,WorldActor[] Actors,WorldNpc[] Npcs) Fixture(string root)
    {
        var map=new WorldMap("Culling fixture",250,250,1,
            Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var artwork=new WorldArtwork(root);
        var goat=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Goat");
        var actors=Enumerable.Range(0,200).Select(i=>new WorldActor(i+1,"Offline",i<50?34+i%10:100+i%20,i<50?37+i/10:100+i/20,
            i%4,i%2,0,1,0,100,100,new int[9])).ToArray();
        var large=Enumerable.Range(1,artwork.Npcs.Count).FirstOrDefault(id=>artwork.Npcs.Name(id)?.Contains("Murk",StringComparison.OrdinalIgnoreCase)==true);
        var npcs=actors.Select(a=>new WorldNpc(a.Id,large>0 && a.Id%3==0?large:goat,a.X,a.Y,a.Direction)).ToArray();
        return (map,artwork,actors,npcs);
    }
    public static int Run(string root)
    {
        var (map,artwork,actors,npcs)=Fixture(root);
        var camera=new WorldCamera(40,40,320,320);
        var checks=0;
        void Check(bool valid,string why){checks++;if(!valid)throw new Exception("Scene culling: "+why);}
        var motion=new WorldMotion();
        motion.Update(actors.Select(a=>(false,a.Id,a.X-1,a.Y)).Concat(npcs.Select(n=>(true,n.Id,n.X-1,n.Y))),0);
        motion.Update(actors.Select(a=>(false,a.Id,a.X,a.Y)).Concat(npcs.Select(n=>(true,n.Id,n.X,n.Y))),.25);
        var folder=Path.Combine(Path.GetDirectoryName(root)!,"artifacts","scene-culling-20261022");
        Directory.CreateDirectory(folder);
        foreach(var scale in new[]{.5,1.0,1.5})foreach(var phase in Enumerable.Range(0,5))
        {
            const long now=10000;
            var renderedMap=phase==3?map with {LightMode=1}:map;
            var posed=actors.Select(a=>a with {Sitting=phase==1,ChairSitting=phase==1 && a.Id%2==0,
                Mounted=phase==4 && a.Id%2==0,AttackStartedMilliseconds=phase==2?now-250:null,
                CastStartedMilliseconds=phase==3?now-100:null}).ToArray();
            var npcPoses=npcs.Select(n=>phase==4?n with {StatusMode=4}:n).ToArray();
            WorldSceneEffect[] effects=[new(1,40,40,now-100),new(1,90,90,now-100)];
            WorldPlayerEffect[] attached=[new(199,1,now-100,1000)];
            WorldGroundItem[] items=[new(1,563,1,40,40),new(2,563,1,34,39),new(3,563,1,90,90)];
            WorldRangedTrace[] traces=[new(40,40,0,2,0,now-50),new(90,90,0,2,0,now-50)];
            CutscenePresentation? scene=phase==4?new(1,"playing","",null,[],[],null,0,false)
                {Distortion=new(4,50,now-100),Shake=new(3,20,now-100)}:null;
            var baselinePicking=new WorldPicking();var culledPicking=new WorldPicking();
            Raster Render(bool enabled,WorldPicking picking)
            {
                artwork.SceneCullingEnabled=enabled;
                return WorldRenderer.Render(renderedMap,root,posed,camera,artwork,npcPoses,motion:motion,seconds:.375,
                    picking:picking,effects:effects,playerEffects:attached,groundItems:items,rangedTraces:traces,cutscene:scene,
                    questNpcDefinitions:npcs.Select(n=>n.DefinitionId).ToHashSet(),scale:scale,presentationMilliseconds:now);
            }
            var baseline=Render(false,baselinePicking);var culled=Render(true,culledPicking);
            Check(baseline.Rgba.SequenceEqual(culled.Rgba),$"pixels differ at scale {scale}, phase {phase}");
            var same=true;
            for(var y=0;y<320;y++)for(var x=0;x<320;x++)
                same &= baselinePicking.ActorAt(x,y)==culledPicking.ActorAt(x,y) && baselinePicking.NpcAt(x,y)==culledPicking.NpcAt(x,y);
            Check(same,"Culling changed visible picking");
            if(scale==1 && phase==2)
            {
                File.WriteAllBytes(Path.Combine(folder,"baseline.png"),WorldRenderer.Png(baseline));
                File.WriteAllBytes(Path.Combine(folder,"culled.png"),WorldRenderer.Png(culled));
            }
        }
        artwork.SceneCullingEnabled=true;
        var metrics=new WorldRenderMetrics();
        WorldRenderer.Render(map,root,actors,camera,artwork,npcs,metrics:metrics);
        Check(metrics.SceneEntities<100 && metrics.CulledEntities>300,"Distant entities were not removed before sorting");
        return checks;
    }
    public static void Benchmark(string root)
    {
        var (map,artwork,actors,npcs)=Fixture(root);
        var camera=new WorldCamera(40,40,320,320);
        foreach(var dense in new[]{false,true})foreach(var enabled in new[]{false,true})
        {
            var displayedActors=dense?actors.Select(a=>a with {X=40,Y=40}).ToArray():actors;
            var displayedNpcs=dense?npcs.Select(n=>n with {X=40,Y=40}).ToArray():npcs;
            artwork.SceneCullingEnabled=enabled;
            var metrics=new WorldRenderMetrics();
            void Render()=>WorldRenderer.Render(map,root,displayedActors,camera,artwork,displayedNpcs,metrics:metrics,presentationMilliseconds:10000);
            for(var i=0;i<10;i++)Render();
            var times=new double[50];var bytes=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<times.Length;i++){var watch=Stopwatch.GetTimestamp();Render();times[i]=Stopwatch.GetElapsedTime(watch).TotalMilliseconds;}
            bytes=(GC.GetAllocatedBytesForCurrentThread()-bytes)/times.Length;Array.Sort(times);
            Console.WriteLine($"Scene culling {enabled}, dense {dense}: {times[25]:F3} ms median, {bytes} bytes/frame, {metrics.SceneEntities} sorted entities");
        }
    }
}

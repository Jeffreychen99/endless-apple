using Endless.Apple.World;
using Endless.Apple.Protocol;
using System.Diagnostics;
using System.Text.Json;

internal static class TerrainCacheTests
{
    public static int Run(string root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Terrain cache: "+why);checks++;}
        var cached=new WorldArtwork(root);var reference=new WorldArtwork(root){TerrainCacheEnabled=false};
        foreach(var mapId in new[]{1,15,1331})
        {
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps",$"{mapId:00000}.emf")));
            foreach(var scale in new[]{.25,1,2.5})foreach(var phase in new[]{0,1,3})
            {
                var camera=new WorldCamera(map.Width/2.0+.25,map.Height/2.0+.75,390,480);
                var baseline=WorldRenderer.Render(map,root,[],camera,reference,animationFrame:phase,scale:scale,presentationMilliseconds:10000);
                for(var repeat=0;repeat<3;repeat++)
                {
                    var frame=WorldRenderer.Render(map,root,[],camera,cached,animationFrame:phase,scale:scale,presentationMilliseconds:10000);
                    Check(frame.Rgba.SequenceEqual(baseline.Rgba),"exact original-map pixels across maps, scales and animation phases");
                    // A caller may overwrite the whole returned frame; it never owns cached bytes.
                    frame.Rgba.AsSpan().Fill(99);
                }
            }
        }
        Check(cached.TerrainCache.Hits>=27,"stable terrain actually reuses cached pixels");
        Check(cached.TerrainCache.RetainedBytes<=TerrainFrameCache.MaximumBytes,"bounded terrain storage");
        var ae=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf")));
        foreach(var camera in new[]{new WorldCamera(40.25,40.75,390,480),new(40.5,40.75,390,480),new(40.5,40.75,320,396)})
        {
            var actual=WorldRenderer.Render(ae,root,[],camera,cached,presentationMilliseconds:10000);
            Check(actual.Rgba.SequenceEqual(WorldRenderer.Render(ae,root,[],camera,reference,presentationMilliseconds:10000).Rgba),"fractional pan/resize invalidates terrain");
        }
        var scene=new CutscenePresentation(0,"playing","",null,[],[],null,0,false){Distortion=new(4,50,1000)};
        var centered=new WorldCamera(40.25,40.75,390,480);
        foreach(var now in new[]{1100L,1200L,6000L})
        {
            var hitCount=cached.TerrainCache.Hits;
            var actual=WorldRenderer.Render(ae,root,[],centered,cached,cutscene:scene,presentationMilliseconds:now);
            var expected=WorldRenderer.Render(ae,root,[],centered,reference,cutscene:scene,presentationMilliseconds:now);
            Check(actual.Rgba.SequenceEqual(expected.Rgba) && cached.TerrainCache.Hits==hitCount,"time-varying distortion bypasses cached terrain");
        }
        for(var step=0;step<4;step++)
        {
            var actor=new WorldActor(42,"Synthetic",40+step,41,step,0,0,1,0,100,100,new int[9]);
            var firstPicking=new WorldPicking();var secondPicking=new WorldPicking();
            var actual=WorldRenderer.Render(ae,root,[actor],centered,cached,picking:firstPicking);
            var expected=WorldRenderer.Render(ae,root,[actor],centered,reference,picking:secondPicking);
            Check(actual.Rgba.SequenceEqual(expected.Rgba),"dynamic actor pixels stay independent of cached terrain");
            for(var y=0;y<480;y+=7)for(var x=0;x<390;x+=7)
                Check(firstPicking.ActorAt(x,y)==secondPicking.ActorAt(x,y),"terrain reuse preserves actor picking");
        }
        // A normal cache entry is released for oversized exports instead of growing without bound.
        var isolated=new TerrainFrameCache();var key=new TerrainFrameCache.Key(ae,cached.Archive(4),0,0,1,1,1,0);
        var small=new byte[4];isolated.TryCopy(key,small);isolated.TryCopy(key,small);isolated.Capture(key,small);
        Check(isolated.RetainedBytes==4,"cache captures only stable viewports");
        var environment=key with {Map=ae with {LightPhase=2,AmbientVariant=4}};
        Check(isolated.TryCopy(environment,small),"environment-only updates retain cached ground pixels");
        Check(key.GetHashCode()==environment.GetHashCode(),"equivalent terrain keys retain the hash contract");
        var changedLayers=(IReadOnlyList<MapTile>[])ae.Layers.Clone();changedLayers[0]=ae.Layers[0].ToArray();
        var replacement=key with {Map=ae with {Layers=changedLayers}};
        Check(!isolated.TryCopy(replacement,small) && isolated.RetainedBytes==0,"replacement terrain definitions invalidate cached pixels");
        isolated.TryCopy(key,new byte[TerrainFrameCache.MaximumBytes+1]);
        Check(isolated.RetainedBytes==0,"oversized viewport releases prior cache storage");
        // Eviction recycles only detached worker-owned buffers, never a retained chunk.
        var churn=new TerrainChunkCache();var reused=0;var created=0;var output=new byte[64*32*4];
        for(var step=0;step<100;step++)
        {
            var phase=step%4;var x=step*20.0;
            Check(churn.Compose(ae,cached.Archive(4),x,40,64,32,phase,output,(left,top,recycled)=>
            {
                if(recycled is null)created++;else reused++;
                var image=recycled??new Raster(TerrainChunkCache.ChunkWidth,TerrainChunkCache.ChunkHeight,new byte[TerrainChunkCache.ChunkWidth*TerrainChunkCache.ChunkHeight*4]);
                image.Rgba.AsSpan().Fill((byte)(phase+1));return image;
            }),"churn fixture uses bounded canonical chunks");
            Check(output.All(value=>value==phase+1),"recycled chunk bytes are completely replaced before reuse");
        }
        Check(reused>0 && created<=TerrainChunkCache.MaximumBytes/(TerrainChunkCache.ChunkWidth*TerrainChunkCache.ChunkHeight*4),"eviction reuses fixed-size buffers instead of allocating indefinitely");
        Check(churn.RetainedBytes<=TerrainChunkCache.MaximumBytes,"recycling does not increase terrain memory budget");
        var updateCache=new TerrainFrameCache();var updateChunks=new TerrainChunkCache();
        var updateTimes=new List<double>();var uncachedTimes=new List<double>();var groundCamera=new WorldCamera(40.25,40.75,390,480);
        for(var round=0;round<24;round++)
        {
            var snapshot=ae with {LightPhase=round%4,AmbientVariant=round%16};
            Raster? actual=null,expected=null;
            foreach(var useCache in round%2==0?new[]{false,true}:new[]{true,false})
            {
                var start=Stopwatch.GetTimestamp();
                var rendered=TerrainRenderer.Render(snapshot,cached.Archive(4),groundCamera,0,1,null,useCache?updateCache:null,useCache?updateChunks:null);
                var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if(useCache)actual=rendered;else expected=rendered;
                if(round>=4)(useCache?updateTimes:uncachedTimes).Add(elapsed);
            }
            Check(actual!.Rgba.SequenceEqual(expected!.Rgba),"environment-only snapshots preserve exact terrain pixels");
        }
        Check(updateCache.Hits>=20,"environment changes do not repeatedly invalidate terrain frames");
        var chunkHits=updateChunks.Hits;
        TerrainRenderer.Render(ae with {LightPhase=1},cached.Archive(4),new WorldCamera(40.5,40.75,390,480),0,1,null,null,updateChunks);
        Check(updateChunks.Hits>chunkHits,"environment update while panning reuses canonical chunks");
        foreach(var changed in new[]{ae with {FillTile=0},ae with {Width=ae.Width-1},ae with {Layers=changedLayers}})
        {
            var actual=TerrainRenderer.Render(changed,cached.Archive(4),groundCamera,0,1,null,updateCache,updateChunks);
            var expected=TerrainRenderer.Render(changed,cached.Archive(4),groundCamera,0,1,null);
            Check(actual.Rgba.SequenceEqual(expected.Rgba),"terrain definition changes invalidate both caches");
        }
        updateTimes.Sort();uncachedTimes.Sort();
        Console.WriteLine($"Environment-update ground median ms: uncached={uncachedTimes[10]:F4}, cached={updateTimes[10]:F4}; cached hits={updateCache.Hits}.");
        var desktop=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var groundLayers=new IReadOnlyList<MapTile>[14];
        Array.Fill<IReadOnlyList<MapTile>>(groundLayers,Array.Empty<MapTile>());
        groundLayers[0]=[new(1,1,25),new(2,1,1609)];
        var animatedMap=new WorldMap("Desktop strip fixture",4,4,1,groundLayers);
        var closeCamera=new WorldCamera(1.5,1,160,96);
        var desktopArchive=desktop.Archive(4);
        Check(desktopArchive.BitmapSize(25)?.Width==256 && desktopArchive.BitmapSize(1609)?.Width==257,
            "fixture uses both original ground strip widths");
        var animatedCache=new TerrainFrameCache();var animatedChunks=new TerrainChunkCache();
        foreach(var (now,expected) in new (long,int)[]{(0,4),(100,8),(200,12),(300,16),(400,4),(500,9),(1500,19),(2000,4)})
        {
            var phase=desktop.DesktopTerrainPhase(animatedMap,now);
            Check(phase==expected,"mixed ground frames follow the independent Windows clock rates");
            var plain=TerrainRenderer.Render(animatedMap,desktopArchive,closeCamera,0,1,desktopPhase:phase);
            for(var repeat=0;repeat<3;repeat++)
            {
                var raster=TerrainRenderer.Render(animatedMap,desktopArchive,closeCamera,0,1,
                    cache:animatedCache,chunks:animatedChunks,desktopPhase:phase);
                Check(raster.Rgba.AsSpan().SequenceEqual(plain.Rgba),"both animation indices participate in frame and chunk reuse");
            }
        }
        Check(desktop.AnimationInterval(animatedMap)==100 && animatedCache.Hits>=8 && animatedChunks.Hits>0,
            "mixed strips schedule the fast rate and hit both caches");
        var staticLayers=(IReadOnlyList<MapTile>[])groundLayers.Clone();staticLayers[0]=[];
        var staticMap=animatedMap with {Layers=staticLayers};
        var clockCache=new TerrainFrameCache();var sharedPhaseCache=new TerrainFrameCache();
        for(var frame=0;frame<24;frame++)
        {
            var prior=TerrainRenderer.Render(staticMap,desktopArchive,closeCamera,frame,1,cache:sharedPhaseCache);
            var phase=desktop.DesktopTerrainPhase(staticMap,250L*frame);
            var current=TerrainRenderer.Render(staticMap,desktopArchive,closeCamera,frame,1,cache:clockCache,desktopPhase:phase);
            Check(phase==0 && current.Rgba.AsSpan().SequenceEqual(prior.Rgba),"static ground retains exact pixels over changing global phases");
        }
        Check(desktop.AnimationInterval(staticMap)==int.MaxValue && clockCache.Hits==22 && sharedPhaseCache.Hits==0,
            "static ground reuses settled pixels across global phase changes");
        // Paired alternating full frames: same CPU workload and original art.
        var times=new Dictionary<string,double>();var cameraStill=new WorldCamera(40.25,40.75,390,480);
        var referenceSamples=new List<double>();var cachedSamples=new List<double>();
        for(var round=0;round<24;round++)
        foreach(var (name,art) in round%2==0?new[]{("reference",reference),("cached",cached)}:new[]{("cached",cached),("reference",reference)})
        {
            var start=Stopwatch.GetTimestamp();WorldRenderer.Render(ae,root,[],cameraStill,art);
            var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if(round>=4)(name=="reference"?referenceSamples:cachedSamples).Add(elapsed);
        }
        referenceSamples.Sort();cachedSamples.Sort();times["reference"]=referenceSamples[10];times["cached"]=cachedSamples[10];
        Console.WriteLine("Terrain cache offline Mac full-frame medians (ms): "+JsonSerializer.Serialize(times));
        return checks;
    }
}

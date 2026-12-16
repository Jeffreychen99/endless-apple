using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class EngineOptimizationTests
{
    public static int Run(string root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Engine optimization: "+why);checks++;}
        var groups=new CachedEffectGroups<WorldPlayerEffect>(e=>e.PlayerId);
        var first=new WorldPlayerEffect(1,2,100,500);var second=first with {PlayerId=2};
        var values=new List<WorldPlayerEffect>{first,second,first};
        var original=groups.Update(values)!;
        Check(original[1].SequenceEqual(new[]{first,first}),"effect order and duplicate emissions preserved");
        Check(ReferenceEquals(original,groups.Update(values.ToArray())) && groups.Rebuilds==1,"equal copied snapshots reuse grouping");
        values[1]=second with {EffectId=3};
        Check(!ReferenceEquals(original,groups.Update(values)) && groups.Rebuilds==2,"same collection content changes rebuild grouping");
        Check(groups.Update([]) is null && groups.Update(null) is null,"effect removal releases stale grouping");
        Check(groups.Update([first])![2].Count()==0 && groups.Rebuilds==3,"re-added effects contain no stale owners");
        var actors=Enumerable.Range(1,5).Select(i=>new WorldActor(i,"Synthetic",4,5,0,0,0,1,0,100,100,new int[9])).ToArray();
        var view=new PresentedActors();view.Set(actors,3,(5,5));
        Check(view.Count==5 && view.Select(a=>a.Id).SequenceEqual(actors.Select(a=>a.Id)),"presentation view retains actor order");
        Check(view[2].X==5 && view[2].Direction==3 && actors[2].X==4 && ReferenceEquals(view[1],actors[1]),"only local presentation replaced; immutable snapshot untouched");
        view.Set(actors,99,(8,8));Check(view.SequenceEqual(actors),"absent player does not alter other actors");
        view.Clear();Check(view.Count==0,"presentation view releases captured scene");
        for(var i=0;i<80;i++)
        {
            var width=i%2==0?250:13;var height=i%3==0?250:11;var tx=Math.Min(width-1,9);var ty=Math.Min(height-1,8);
            var route=WorldPathfinder.RouteWithCost(width,height,0,0,tx,ty,(_,_,x,y)=>x!=3||y==4);
            Check(route is {Cost:17,Path.Steps:17,Path.Direction:0},"workspace resizing preserves cost and tie order");
        }
        var nested=false;
        var outer=WorldPathfinder.Route(15,15,0,0,9,8,(_,_,_,_)=>{
            if(!nested){nested=true;Check(WorldPathfinder.Route(5,5,0,0,4,4,(_,_,_,_)=>true)?.Steps==8,"nested search owns independent workspace");}return true;});
        Check(outer?.Steps==17,"outer search survives callback re-entry");
        try{WorldPathfinder.Route(5,5,0,0,4,4,(_,_,_,_)=>throw new InvalidOperationException("fixture"));throw new Exception("Expected callback exception");}
        catch(InvalidOperationException){}
        Check(WorldPathfinder.Route(5,5,0,0,4,4,(_,_,_,_)=>true)?.Steps==8,"failed search releases queue state");
        var parallel=Enumerable.Range(0,16).Select(i=>Task.Run(()=>WorldPathfinder.Route(40,40,0,0,20+i%5,20,(_,_,_,_)=>true)?.Steps==40+i%5)).ToArray();
        Task.WaitAll(parallel);Check(parallel.All(t=>t.Result),"concurrent searches never share mutable workspace");
        var cached=new WorldArtwork(root);var reference=new WorldArtwork(root){TerrainCacheEnabled=false};
        var archive=cached.Archive(4);var before=archive.MissingBitmapCacheHits;
        Check(archive.OptionalBitmap(999999) is null && archive.OptionalBitmap(999999) is null && archive.MissingBitmapCacheHits==before+1,"confirmed missing artwork bypasses repeated directory search");
        var map15=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var graphic=map15.FillTile>0?map15.FillTile:WorldRenderPlan.For(map15).Terrain.Values.First(v=>v>0);
        archive.AliasGraphic(999999,graphic);
        Check(ReferenceEquals(archive.OptionalBitmap(999999),archive.Bitmap(graphic)),"raw negative cache cannot poison an alias");
        var random=new Random(7451);
        foreach(var id in new[]{1,15,368,392,1331})
        {
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,$"data/maps/{id:00000}.emf")));
            for(var frame=0;frame<32;frame++)
            {
                var centerX=frame<4?new[]{-.25,0.0,map.Width-1.1,map.Width+2.2}[frame]:random.NextDouble()*map.Width;
                var centerY=frame<4?new[]{-.125,0.0,map.Height-1.1,map.Height+2.2}[frame]:random.NextDouble()*map.Height;
                var camera=new WorldCamera(centerX,centerY,frame%2==0?390:391,frame%3==0?481:480);
                var actual=WorldRenderer.Render(map,root,[],camera,cached,animationFrame:frame%4,presentationMilliseconds:10000);
                var expected=WorldRenderer.Render(map,root,[],camera,reference,animationFrame:frame%4,presentationMilliseconds:10000);
                Check(actual.Rgba.SequenceEqual(expected.Rgba),$"scrolling terrain exact pixels on map {id}, frame {frame}");
                actual.Rgba.AsSpan().Fill(47);
                Check(cached.TerrainChunks.RetainedBytes<=TerrainChunkCache.MaximumBytes,"chunk memory bounded across pans/phases");
            }
        }
        Check(cached.TerrainChunks.Hits>0,"scrolling uses canonical chunk hits");
        var isolated=new TerrainChunkCache();
        Check(!isolated.Compose(map15,archive,40,40,1600,1200,0,new byte[1600*1200*4],(_,_,_)=>throw new Exception("Oversized viewport must bypass chunks")),
            "large viewport cannot thrash its own bounded cache");
        var hits=cached.TerrainChunks.Hits;
        WorldRenderer.Render(map15,root,[],new(40.1,40.2,390,480),cached,scale:.75,presentationMilliseconds:10000);
        Check(cached.TerrainChunks.Hits==hits,"scaled rendering retains original fallback");
        // Saved original-art frames are useful for a second visual review; opt-in only.
        if(Environment.GetEnvironmentVariable("EO_ENGINE_PREVIEWS") is {} directory)
        {
            Directory.CreateDirectory(directory);
            foreach(var step in new[]{0,1,2})
            {
                var camera=new WorldCamera(40.123+step*.31,40.317+step*.11,390,700);
                var image=WorldRenderer.Render(map15,root,[actors[0] with {X=40,Y=41}],camera,cached,animationFrame:step,presentationMilliseconds:10000);
                File.WriteAllBytes(Path.Combine(directory,$"scroll-{step}.png"),WorldRenderer.Png(image));
            }
        }
        return checks;
    }
}

using System.Diagnostics;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class EnginePerformanceTests
{
    public static int Run(string root)
    {
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var artwork=new WorldArtwork(root);var renderer=new WorldFrameRenderer(root,artwork);
        var actors=Enumerable.Range(1,80).Select(i=>new WorldActor(i,"Synthetic",40+i%5,40+i/5,i%4,0,0,1,0,100,100,new int[9])).ToArray();
        var target=new Raster(390,480,new byte[390*480*4]);var picking=new WorldPicking();
        var effects=Enumerable.Range(1,20).Select(i=>new WorldPlayerEffect(i,1,10000,10000)).ToArray();
        var result=new Dictionary<string,object>();
        void Measure(string name,Action<int> action,int samples=80)
        {
            for(var i=0;i<10;i++)action(i);
            var times=new double[samples];var startBytes=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<samples;i++){var t=Stopwatch.GetTimestamp();action(i);times[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;}
            var bytes=(GC.GetAllocatedBytesForCurrentThread()-startBytes)/samples;Array.Sort(times);
            result[name]=new {medianMs=times[samples/2],bytesPerOperation=bytes};
        }
        Measure("scrollingFrame",i=>{
            var input=new WorldFrameInput(map,1,i,390,480,1,actors,[],[],new HashSet<(int,int)>(),null,[],effects.ToArray(),[],1,true,(41,40),
                (40.123+i*.03125,40.317+i*.0078125),null,true,0){LocalPrediction=true};
            renderer.Render(input,target,picking,10+i*.016);
        });
        Measure("pathSearch",i=>WorldPathfinder.Route(250,250,1,1,80+i%7,90,(_,_,_,_)=>true));
        Console.WriteLine("Engine performance offline Mac: "+JsonSerializer.Serialize(result));
        return 1;
    }
}

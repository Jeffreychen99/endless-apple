using System.Diagnostics;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class FramePipelineBenchmarks
{
    public static void Run(string[] args)
    {
        string? Option(string name)=>args.SkipWhile(a=>a!=name).Skip(1).FirstOrDefault();
        var root=Option("--assets")??throw new ArgumentException("--assets is required");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var assets=new WorldAssetStore(root);var renderer=new WorldFrameRenderer(root,new(root,assets:assets));
        var actors=Enumerable.Range(1,24).Select(id=>new WorldActor(id,"Offline",35+id%6,35+id/6,id%4,0,0,1,0,100,100,new int[9])).ToArray();
        var input=new WorldFrameInput(map,1,0,640,700,1,actors,[],[],new HashSet<(int,int)>(),null,[],[],[],1,false,null,null,null,true,0);
        var pool=new FrameBufferPool();var picking=new WorldPicking();
        void Unpooled()=>renderer.Render(input,new(640,700,new byte[640*700*4]),picking,1);
        void Pooled(){using var lease=pool.Rent(640,700);renderer.Render(input,lease.Raster,picking,1);}
        for(var i=0;i<12;i++){Unpooled();Pooled();}
        var oldTimes=new List<double>(100);var newTimes=new List<double>(100);long oldBytes=0,newBytes=0;
        void Sample(Action render,List<double> times,ref long bytes)
        {var allocated=GC.GetAllocatedBytesForCurrentThread();var started=Stopwatch.GetTimestamp();render();bytes+=GC.GetAllocatedBytesForCurrentThread()-allocated;times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);}
        for(var i=0;i<100;i++)
        {
            if(i%2==0){Sample(Unpooled,oldTimes,ref oldBytes);Sample(Pooled,newTimes,ref newBytes);}
            else{Sample(Pooled,newTimes,ref newBytes);Sample(Unpooled,oldTimes,ref oldBytes);}
        }
        oldTimes.Sort();newTimes.Sort();
        var json=JsonSerializer.Serialize(new {environment="development Mac CPU; not phone FPS",pairs=100,width=640,height=700,
            unpooledMedianMs=oldTimes[50],pooledMedianMs=newTimes[50],unpooledP95Ms=oldTimes[95],pooledP95Ms=newTimes[95],
            unpooledBytesPerFrame=oldBytes/100,pooledBytesPerFrame=newBytes/100},new JsonSerializerOptions{WriteIndented=true});
        if(Option("--benchmark-output") is {} path)File.WriteAllText(path,json);
        Console.WriteLine(json);
    }
}

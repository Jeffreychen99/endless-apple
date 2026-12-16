using System.Diagnostics;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapRenderBenchmarks
{
    public static void Run(string root)
    {
        SceneCullingTests.Benchmark(root);
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf")));
        var artwork=new WorldArtwork(root);
        var actor=new WorldActor(1,"Offline",map.Width/2,map.Height/2,0,0,0,1,0,100,100,new int[9]);
        var goat=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Goat");
        WorldActor[] actors=[actor];WorldNpc[] npcs=[new(1,goat,actor.X+1,actor.Y,0)];
        var camera=new WorldCamera(actor.X,actor.Y,320,396);
        var fitCamera=new WorldCamera((map.Width-1)/2.0,(map.Height-1)/2.0,320,396);
        var fit=Math.Min(300.0/((map.Width+map.Height)*32),290.0/((map.Width+map.Height)*16));
        void Measure(string name,Func<Raster> render)
        {
            for(var i=0;i<2;i++)render();
            var times=new double[8];var allocated=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<times.Length;i++){var start=Stopwatch.GetTimestamp();render();times[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;}
            var bytes=(GC.GetAllocatedBytesForCurrentThread()-allocated)/times.Length;
            Array.Sort(times);Console.WriteLine($"{name}: median {times[times.Length/2]:F2} ms, {bytes/1048576.0:F2} MiB allocated/frame");
        }
        Console.WriteLine($"Offline Aeven rendering, {map.Width}×{map.Height}, warm original artwork; timings are this Mac, not phone FPS.");
        Measure("Gameplay / new open-map scene 320×396",()=>WorldRenderer.Render(map,root,actors,camera,artwork,npcs));
        Measure("Removed extra whole-map scene 2048×1536",()=>WorldRenderer.RenderOverview(map,root,actors,npcs,artwork).Image);
        Measure("New Fit scene 320×396",()=>WorldRenderer.Render(map,root,actors,fitCamera,artwork,npcs,scale:fit));
        var detailedFitCamera=new WorldCamera(fitCamera.X,fitCamera.Y,640,792);
        Measure("New detailed Fit scene 640×792",()=>WorldRenderer.Render(map,root,actors,detailedFitCamera,artwork,npcs,scale:fit*2));
    }
}

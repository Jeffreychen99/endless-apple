using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SpeechRenderBenchmarks
{
    public static void Run(string[] args)
    {
        string? Arg(string name)=>args.SkipWhile(a=>a!=name).Skip(1).FirstOrDefault();
        var root=Arg("--assets")??throw new ArgumentException("Supply offline assets.");
        var output=Arg("--benchmark-output")??throw new ArgumentException("Supply an ignored output path.");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf")));
        var art=new WorldArtwork(root);var camera=new WorldCamera(38,38,640,700);
        var actors=Enumerable.Range(1,24).Select(id=>new WorldActor(id,"Offline",35+id%6,35+id/6,id%4,0,0,1,0,100,100,new int[9])).ToArray();
        var npcs=Enumerable.Range(1,12).Select(id=>new WorldNpc(id,1,34+id%6,36+id/6,id%4)).ToArray();
        var items=Enumerable.Range(1,16).Reverse().Select(id=>new WorldGroundItem(id,1,id*100,35+id%6,35+id/6)).ToArray();
        Raster Frame(double scale)=>WorldRenderer.Render(map,root,actors,camera,art,npcs,groundItems:items,scale:scale);
        var hashes=new Dictionary<string,string>();
        foreach(var scale in new[]{.25,1,2})hashes[scale.ToString(System.Globalization.CultureInfo.InvariantCulture)]=Convert.ToHexString(SHA256.HashData(Frame(scale).Rgba));
        for(var i=0;i<5;i++)Frame(1);
        var samples=new double[30];var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<samples.Length;i++){var start=Stopwatch.GetTimestamp();Frame(1);samples[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;}
        allocated=(GC.GetAllocatedBytesForCurrentThread()-allocated)/samples.Length;Array.Sort(samples);
        var result=new {MedianMs=samples[15],P95Ms=samples[28],AllocatedBytes=allocated,Hashes=hashes};
        File.WriteAllText(output,JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
        Console.WriteLine($"Offline 640×700 / 24 players,12 NPCs,16 items: median {result.MedianMs:F2}ms; p95 {result.P95Ms:F2}ms; {allocated:N0} bytes/frame. Saved three frame hashes.");
    }
}

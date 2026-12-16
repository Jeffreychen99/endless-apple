using Endless.Apple.World;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

internal static class TerrainViewportBenchmarks
{
    public static void Run(string[] args)
    {
        string? Arg(string key)=>args.SkipWhile(a=>a!=key).Skip(1).FirstOrDefault();
        var root=Arg("--assets")??throw new ArgumentException("Original assets required.");
        var art=new WorldArtwork(root);var hashes=new Dictionary<string,string>();
        foreach(var mapId in new[]{1,15,1331})
        {
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps",$"{mapId:00000}.emf")));
            foreach(var scale in new[]{.25,1,2.5})foreach(var position in new[]{(0.0,0.0),((map.Width-1)/2.0+.25,(map.Height-1)/2.0+.75),((double)map.Width-1,(double)map.Height-1)})foreach(var frame in new[]{0,3})
            {
                var image=WorldRenderer.Render(map,root,[],new(position.Item1,position.Item2,390,480),art,animationFrame:frame,scale:scale);
                hashes[$"{mapId}/{scale}/{position.Item1}/{position.Item2}/{frame}"]=Convert.ToHexString(SHA256.HashData(image.Rgba));
            }
        }
        if(Arg("--baseline") is {} baseline)
        {
            var previous=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(baseline))!;
            if(previous.Count!=hashes.Count || hashes.Any(row=>previous.GetValueOrDefault(row.Key)!=row.Value))throw new Exception("Terrain pixel parity failed.");
            Console.WriteLine($"PASS: {hashes.Count} original-map pixel hashes match before optimization.");
        }
        if(Arg("--write-baseline") is {} output)File.WriteAllText(output,JsonSerializer.Serialize(hashes));
        var ae=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf")));
        var graphic=ae.FillTile>0?ae.FillTile:ae.Layers[0].First(t=>t.Graphic>0).Graphic;
        var large=new WorldMap("Synthetic terrain",250,250,graphic,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        foreach(var scale in new[]{.25,1,2.5})
        {
            Raster Render()=>WorldRenderer.Render(large,root,[],new(124.25,124.75,390,480),art,scale:scale);
            for(var i=0;i<3;i++)Render();var times=new double[16];var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<times.Length;i++){var start=Stopwatch.GetTimestamp();Render();times[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;}
            var allocated=(GC.GetAllocatedBytesForCurrentThread()-before)/times.Length;Array.Sort(times);
            Console.WriteLine($"250x250 terrain, scale {scale}: median {times[8]:F2}ms, {allocated} allocated bytes/frame; {Convert.ToHexString(SHA256.HashData(Render().Rgba))}");
        }
        Console.WriteLine("Offline development-Mac CPU measurement; not iPhone FPS.");
    }
}

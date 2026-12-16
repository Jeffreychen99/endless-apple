using Endless.Apple.World;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
internal static class MapDictionaryBenchmarks
{
    public static void Run(string[] args)
    {
        byte[] Codes(IEnumerable<int> values)=>values.SelectMany(v=>new byte[]{(byte)(v>>8),(byte)v}).ToArray();
        var inputs=new Dictionary<string,byte[]>{["literals"]=Codes(Enumerable.Range(0,30000).Select(i=>i%256)),["growing"]=Codes(new[]{65}.Concat(Enumerable.Range(256,4000))),["repeated"]=Codes(new[]{65}.Concat(Enumerable.Repeat(256,20000)))};
        var rows=new List<object>();
        foreach(var pair in inputs)
        {
            var warm=WorldMap.ExpandDictionary(pair.Value);var timings=new List<double>();long allocation=0;
            for(var sample=0;sample<5;sample++)
            {
                var before=GC.GetAllocatedBytesForCurrentThread();var watch=Stopwatch.StartNew();var output=WorldMap.ExpandDictionary(pair.Value);watch.Stop();
                allocation+=GC.GetAllocatedBytesForCurrentThread()-before;timings.Add(watch.Elapsed.TotalMilliseconds);
                if(!SHA256.HashData(output).SequenceEqual(SHA256.HashData(warm)))throw new Exception("Dictionary result changed between iterations");
            }
            rows.Add(new {name=pair.Key,bytes=warm.Length,sha=Convert.ToHexString(SHA256.HashData(warm)),medianMs=timings.Order().ElementAt(2),allocatedBytes=allocation/5});
        }
        var json=JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true});
        var path=args.SkipWhile(a=>a!="--benchmark-output").Skip(1).FirstOrDefault();if(path is not null)File.WriteAllText(path,json);
        Console.WriteLine(json);
    }
}

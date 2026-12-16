using Endless.Apple.World;
internal static class MapDictionaryTests
{
    private static byte[] Codes(IEnumerable<int> values)=>values.SelectMany(v=>new byte[]{(byte)(v>>8),(byte)v}).ToArray();
    // Independent conventional encoder checks decoding against original bytes.
    private static byte[] Encode(byte[] input)
    {
        var codes=new List<int>();var dictionary=new Dictionary<(int,byte),int>();var next=256;var previous=(int)input[0];
        foreach(var b in input.Skip(1))
        {
            if(dictionary.TryGetValue((previous,b),out var entry)){previous=entry;continue;}
            codes.Add(previous);if(next<65536)dictionary.Add((previous,b),next++);previous=b;
        }
        codes.Add(previous);return Codes(codes);
    }
    public static int Run()
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        void Reject(byte[] data){try{WorldMap.ExpandDictionary(data);}catch(InvalidDataException){count++;return;}throw new Exception("Invalid dictionary stream accepted");}
        Check(WorldMap.ExpandDictionary(Codes([65,66,256,258])).SequenceEqual("ABABABA"u8.ToArray()),"self-referential code golden vector");
        foreach(var literal in new[]{0,1,65,254,255})Check(WorldMap.ExpandDictionary(Codes([literal])).SequenceEqual(new byte[]{(byte)literal}),"all raw literal byte values remain valid");
        var random=new Random(137);
        for(var sample=0;sample<48;sample++)
        {
            var bytes=new byte[1+sample*197];random.NextBytes(bytes);
            if(sample%3==0)for(var i=0;i<bytes.Length;i++)bytes[i]=(byte)(bytes[i]%4);
            Check(WorldMap.ExpandDictionary(Encode(bytes)).SequenceEqual(bytes),"independent encoder round trip");
        }
        var saturated=Enumerable.Range(0,80000).Select(i=>(byte)(i%256)).ToArray();
        Check(WorldMap.ExpandDictionary(Codes(saturated.Select(b=>(int)b))).SequenceEqual(saturated),"dictionary stops adding at65536 without wrapping");
        var full=new byte[120000];random.NextBytes(full);
        Check(WorldMap.ExpandDictionary(Encode(full)).SequenceEqual(full),"independent encoder round trip after dictionary saturation");
        var growing=WorldMap.ExpandDictionary(Codes(new[]{65}.Concat(Enumerable.Range(256,4000))));
        Check(growing.Length==8006001 && growing.All(b=>b==65),"long self-referential phrases retain exact bytes");
        foreach(var data in new byte[][]{[],[0],Codes([256]),Codes([65,257]),[..Codes([65,66]),1],Codes(new[]{65}.Concat(Enumerable.Range(256,5700)))})Reject(data);
        var repeated=new byte[150000];for(var i=0;i<repeated.Length;i++)repeated[i]=(byte)(i%19);
        Check(WorldMap.ExpandDictionary(Encode(repeated)).SequenceEqual(repeated),"long mixed dictionary references retain all output slices");
        return count;
    }
}

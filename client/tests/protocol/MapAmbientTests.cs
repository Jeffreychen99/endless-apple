using Endless.Apple.World;
using Endless.Apple.Protocol;

internal static class MapAmbientTests
{
    public static int Run(string root)
    {
        var maps=Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf").Select(p=>WorldMap.Load(File.ReadAllBytes(p))).ToArray();
        var effects=maps.SelectMany(m=>m.AmbientEffects).ToArray();
        if(maps.Length!=470 || effects.Length!=9574)throw new Exception($"Original map emitter corpus differs: {maps.Length} maps, {effects.Length} emitters");
        if(maps.Sum(m=>m.Signs.Count)!=181 || maps.Sum(m=>m.AreaBanners.Count)!=24)throw new Exception("Emitter decoding moved the subsequent sign/banner fields");
        if(effects.Count(e=>e.Kind==10)!=3960 || effects.Count(e=>e.Kind==1)!=343)throw new Exception("Emitter kind counts differ from independent raw map scan");
        var map15=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var expected=new MapAmbientEffect(56,1,11,2,12,36,1,4,0,0,0,0,88,0,1,12,50);
        if(map15.AmbientEffects[0]!=expected)throw new Exception("Sixteen-byte emitter field alignment differs from official loader 45d530");
        if(!map15.AmbientEffects.Any(e=>e.OffsetX<0))throw new Exception("Signed emitter horizontal offsets were lost");
        var sample=new MapAmbientEffect(2,3,40,4,5,6,7,8,9,10,11,-12,13,9,15,16,17);
        if(sample.DrawPass!=4 || !sample.AlternatePlacement || (sample with {Placement=10}).DrawPass!=0)
            throw new Exception("Packed emitter pass changed");
        Console.WriteLine($"Decoded {effects.Length} original emitters; retained181 in-bounds signs and24 area triggers (three out-of-bounds signs remain excluded).");
        var mechanismCount=0;
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var bytes=File.ReadAllBytes(path);var map=WorldMap.Load(bytes);var offset=134;
            int Number(int width=1){var n=EoWire.Number(bytes.AsSpan(offset,width));offset+=width;return n;}
            void Rows(int size){var rows=Number();for(var row=0;row<rows;row++){Number();var count=Number();offset+=count*size;}}
            void Array(int size){var count=Number();offset+=count*size;}
            Rows(2);Array(18);Array(8);Rows(18);
            var count=Number();var expectedMechanisms=new List<MapMechanism>();var occupied=new HashSet<(int,int)>();
            for(var i=0;i<count;i++)
            {
                var record=bytes.AsSpan(offset,13);offset+=13;
                int x=EoWire.Number(record[..1]),y=EoWire.Number(record.Slice(1,1));
                if(x>=map.Width || y>=map.Height || !occupied.Add((x,y)))continue;
                expectedMechanisms.Add(new(x,y,EoWire.Number(record.Slice(2,1)),EoWire.Number(record.Slice(3,1)),
                    EoWire.Number(record.Slice(4,1)),EoWire.Number(record.Slice(5,2)),EoWire.Number(record.Slice(10,2)),EoWire.Number(record.Slice(12,1))));
            }
            if(!map.Mechanisms.SequenceEqual(expectedMechanisms))throw new Exception("Mechanism field mismatch in "+path);
            mechanismCount+=map.Mechanisms.Count;
        }
        if(mechanismCount==0)throw new Exception("Missing original mechanism metadata");
        Console.WriteLine($"Compared {mechanismCount} physical mechanisms with independent record-offset decoding.");
        return 7+maps.Length;
    }
}

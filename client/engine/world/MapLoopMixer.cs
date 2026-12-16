using System.Runtime.CompilerServices;
namespace Endless.Apple.World;

/// <summary>The three EMF loop slots and the reserved fourth native slot.</summary>
public readonly record struct MapLoopSounds(int First,int Second,int Third,int Fourth=0)
{
    public int this[int index]=>index switch{0=>First,1=>Second,2=>Third,3=>Fourth,_=>0};
}
public readonly record struct MapLoopTarget(int SoundId,int HundredthsOfDecibel);
public readonly record struct MapLoopMix(MapLoopTarget First,MapLoopTarget Second,MapLoopTarget Third,MapLoopTarget Fourth)
{
    public MapLoopTarget this[int index]=>index switch{0=>First,1=>Second,2=>Third,3=>Fourth,_=>default};
}

/// <summary>Original46efd8 nearest hotspot selection and430e68 level calculation.</summary>
public static class MapLoopMixer
{
    public const int SlotCount=4;
    private const int FirstHotspot=89,ExclusiveRange=22;
    public const int StopLevel=-4600,NormalStep=200,StopStep=600;
    // TTimer1's DFM interval is1ms; its mixing branch runs every twentieth callback.
    public const int MixTickMilliseconds=20;
    private static readonly ConditionalWeakTable<IReadOnlyDictionary<(int,int),int>,(int X,int Y)[][]> points=new();
    private static (int X,int Y)[][] Prepare(IReadOnlyDictionary<(int,int),int> tiles)
    {
        var slots=new List<(int,int)>[SlotCount];for(var i=0;i<slots.Length;i++)slots[i]=[];
        foreach(var tile in tiles)if((uint)(tile.Value-FirstHotspot)<SlotCount)slots[tile.Value-FirstHotspot].Add(tile.Key);
        return slots.Select(static list=>list.ToArray()).ToArray();
    }
    public static MapLoopMix Resolve(WorldMap map,int x,int y,int volume)
    {
        volume=Math.Clamp(volume,0,100);if(volume==0 || map.AmbientLoops==default)return default;
        var locations=points.GetValue(map.TileTypes,Prepare);
        return new(ResolveSlot(0),ResolveSlot(1),ResolveSlot(2),ResolveSlot(3));
        MapLoopTarget ResolveSlot(int slot)
        {
            var sound=map.AmbientLoops[slot];if(sound<=0)return default;
            var nearest=(long)ExclusiveRange;
            foreach(var p in locations[slot])nearest=Math.Min(nearest,Math.Abs((long)p.X-x)+Math.Abs((long)p.Y-y));
            if(nearest>=ExclusiveRange)return default;
            return new(sound,Math.Min(0,(26-(int)nearest)*volume*2-4500));
        }
    }
    public static int AdvanceLevel(int level,int target,bool stopping)
        =>level<target?Math.Min(target,level+NormalStep):Math.Max(target,level-(stopping?StopStep:NormalStep));
    public static float Gain(int hundredthsOfDecibel)=>(float)Math.Pow(10,Math.Min(0,hundredthsOfDecibel)/2000.0);
}

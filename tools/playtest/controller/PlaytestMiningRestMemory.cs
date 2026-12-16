namespace Endless.Apple.Playtest;

/// <summary>Observed pursuit exclusions rank rest candidates; live safety still governs.</summary>
public sealed class PlaytestMiningRestMemory
{
    private int mapId,width,height;
    private readonly Dictionary<int,byte[]> masks=[];
    public void Load(int map,int w,int h,IReadOnlyDictionary<int,string>? bits)
    {
        masks.Clear();mapId=map;width=w;height=h;
        if(w<=0 || h<=0 || w>256 || h>256 || bits is null)return;
        var length=(w*h+7)/8;
        foreach(var (definition,encoded) in bits.Take(64))
        {
            if(encoded is null || encoded.Length!=length*2)continue;
            try {masks[definition]=Convert.FromHexString(encoded);}
            catch(FormatException) {} // Malformed memory cannot create a safe candidate.
        }
    }
    public bool Prefers(int map,int w,int h,int x,int y,IReadOnlyList<int> definitions)
    {
        if(map!=mapId || w!=width || h!=height || x<0 || x>=w || y<0 || y>=h || definitions.Count==0)return false;
        var index=y*w+x;
        foreach(var definition in definitions)
            if(!masks.TryGetValue(definition,out var bits) || (bits[index/8]&(1<<(index%8)))==0)return false;
        return true;
    }
    public int Preference(int map,int w,int h,int x,int y,IReadOnlyList<int> definitions)
    {
        if(!Prefers(map,w,h,x,y,definitions))return 0;
        // Prefer the interior of an observed area, not a single boundary square.
        return 1+new[]{(x-1,y),(x+1,y),(x,y-1),(x,y+1)}.Count(p=>Prefers(map,w,h,p.Item1,p.Item2,definitions));
    }

}

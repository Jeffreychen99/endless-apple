using Endless.Apple.Protocol;
using System.Runtime.CompilerServices;

namespace Endless.Apple.World;

/// <summary>One worker-owned terrain image; moving cameras bypass capture until stable.</summary>
internal sealed class TerrainFrameCache
{
    internal readonly record struct Key(WorldMap Map,EgfArchive Archive,double X,double Y,int Width,int Height,double Scale,int Phase,bool Transparent=false,bool PressureTerrain=false)
    {
        // Map is a record, but this worker cache follows asset ownership, not structural equality.
        public bool Equals(Key other)=>Map.SharesTerrain(other.Map) && ReferenceEquals(Archive,other.Archive)
            && X.Equals(other.X) && Y.Equals(other.Y) && Width==other.Width && Height==other.Height && Scale.Equals(other.Scale) && Phase==other.Phase && Transparent==other.Transparent
            && PressureTerrain==other.PressureTerrain && (!PressureTerrain || Map.SharesPressureRules(other.Map));
        public override int GetHashCode()=>HashCode.Combine(HashCode.Combine(Map.TerrainIdentityHash(),RuntimeHelpers.GetHashCode(Archive),X,Y,Width,Height,Scale,Phase),Transparent,PressureTerrain);
    }
    internal const int MaximumBytes=8*1024*1024;
    private Key? observed,cached;
    private byte[]? pixels;
    private bool repeated;
    internal int Hits {get;private set;}
    internal int RetainedBytes=>pixels?.Length??0;
    public bool TryCopy(Key key,Span<byte> destination)
    {
        if(destination.Length>MaximumBytes){Clear();return false;}
        if(cached==key && pixels is not null)
        {pixels.CopyTo(destination);Hits++;return true;}
        repeated=observed==key;observed=key;
        // Do not retain a previous map or viewport after travel/resize.
        if(cached is {} previous && (!previous.Map.SharesTerrain(key.Map) || previous.Width!=key.Width || previous.Height!=key.Height))
        {cached=null;pixels=null;}
        return false;
    }
    public void Capture(Key key,ReadOnlySpan<byte> source)
    {
        if(!repeated || observed!=key || source.Length>MaximumBytes)return;
        if(pixels?.Length!=source.Length)pixels=new byte[source.Length];
        source.CopyTo(pixels);cached=key;
    }
    public void Clear(){observed=cached=null;pixels=null;repeated=false;}
}

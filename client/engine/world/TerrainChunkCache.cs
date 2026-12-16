namespace Endless.Apple.World;

/// <summary>Worker-owned, bounded canonical ground chunks. Dynamic layers never enter this cache.</summary>
internal sealed class TerrainChunkCache
{
    internal const int ChunkWidth=256,ChunkHeight=128,MaximumBytes=8*1024*1024;
    private sealed record Entry(Raster Image){public long Used;}
    private readonly Dictionary<(int Phase,int X,int Y),Entry> chunks=[];
    private WorldMap? map;
    private EgfArchive? archive;
    private long clock;
    private bool transparent,pressureTerrain;
    internal int Hits {get;private set;}
    internal int RetainedBytes=>chunks.Count*ChunkWidth*ChunkHeight*4;
    internal void Clear(){chunks.Clear();map=null;archive=null;}
    internal bool Compose(WorldMap nextMap,EgfArchive nextArchive,double centerX,double centerY,int width,int height,int phase,
        byte[] target,Func<int,int,Raster?,Raster>? fixtureRender=null,bool transparentBackground=false,bool pressure=false)
    {
        if(map is null || !map.SharesTerrain(nextMap) || !ReferenceEquals(archive,nextArchive) || transparent!=transparentBackground
            || pressureTerrain!=pressure || pressure && !map.SharesPressureRules(nextMap))
        {Clear();map=nextMap;archive=nextArchive;transparent=transparentBackground;pressureTerrain=pressure;}
        if(target.Length>MaximumBytes || width<64 || height<32){Clear();return false;}
        var offsetX=width/2.0+(-centerX+centerY)*32;
        var offsetY=height/2.0+(-centerX-centerY)*16;
        if(!double.IsFinite(offsetX) || !double.IsFinite(offsetY) || Math.Abs(offsetX)>10000000 || Math.Abs(offsetY)>10000000)return false;
        // Canonical integer translation is stable except at floating-point integer
        // boundaries. Binary-exact camera coordinates are safe at those boundaries;
        // other borderline cases retain the original renderer.
        bool Stable(double offset)=>Math.Abs(offset-Math.Round(offset))>1e-8
            || centerX*32==Math.Round(centerX*32) && centerY*32==Math.Round(centerY*32);
        if(!Stable(offsetX) || !Stable(offsetY))return false;
        var dx=(int)Math.Floor(offsetX);var dy=(int)Math.Floor(offsetY);
        var firstX=(int)Math.Floor(-dx/(double)ChunkWidth);var lastX=(int)Math.Floor((width-1.0-dx)/ChunkWidth);
        var firstY=(int)Math.Floor(-dy/(double)ChunkHeight);var lastY=(int)Math.Floor((height-1.0-dy)/ChunkHeight);
        // A viewport larger than the cache would evict its own earlier chunks
        // on every frame. Keep that export on the ordinary renderer instead.
        if((lastX-firstX+1L)*(lastY-firstY+1)>MaximumBytes/(ChunkWidth*ChunkHeight*4))return false;
        for(var y=firstY;y<=lastY;y++)for(var x=firstX;x<=lastX;x++)
        {
            var key=(phase,x,y);
            if(!chunks.TryGetValue(key,out var entry))
            {
                if(RetainedBytes+ChunkWidth*ChunkHeight*4>MaximumBytes)
                {
                    var oldestKey=default((int Phase,int X,int Y));
                    Entry? oldestEntry=null;
                    foreach(var candidate in chunks)
                    {
                        if(oldestEntry is null || candidate.Value.Used<oldestEntry.Used)
                        {
                            oldestKey=candidate.Key;
                            oldestEntry=candidate.Value;
                        }
                    }
                    var recycled=oldestEntry!;
                    chunks.Remove(oldestKey);
                    var image=RenderChunk(x,y,recycled.Image);
                    entry=ReferenceEquals(image,recycled.Image)?recycled:new(image);
                }
                else entry=new(RenderChunk(x,y,null));
                chunks.Add(key,entry);
            }
            else Hits++;
            entry.Used=++clock;
            var left=x*ChunkWidth+dx;var top=y*ChunkHeight+dy;
            var fromX=Math.Max(0,-left);var toX=Math.Min(ChunkWidth,width-left);
            var fromY=Math.Max(0,-top);var toY=Math.Min(ChunkHeight,height-top);
            for(var row=fromY;row<toY;row++)
                entry.Image.Rgba.AsSpan((row*ChunkWidth+fromX)*4,(toX-fromX)*4)
                    .CopyTo(target.AsSpan(((top+row)*width+left+fromX)*4));
        }
        return true;

        Raster RenderChunk(int x,int y,Raster? recycled)
        {
            int left=x*ChunkWidth,top=y*ChunkHeight;
            return fixtureRender is null
                ? TerrainRenderer.RenderChunk(nextMap,nextArchive,left,top,phase,recycled,transparentBackground,pressure)
                : fixtureRender(left,top,recycled);
        }
    }
}

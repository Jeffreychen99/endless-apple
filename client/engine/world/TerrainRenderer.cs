using Endless.Apple.Protocol;
using System.Runtime.InteropServices;
namespace Endless.Apple.World;
using static RasterBlitter;

/// <summary>Ground-only composition and its bounded worker-owned caches.</summary>
internal static class TerrainRenderer
{
    internal static Raster RenderChunk(WorldMap map, EgfArchive terrain, int left, int top,
        int phase, Raster? target, bool transparentBackground,bool pressureTerrain=false)
    {
        double u = left + TerrainChunkCache.ChunkWidth / 2.0;
        double v = top + TerrainChunkCache.ChunkHeight / 2.0;
        var camera = new WorldCamera((u/32+v/16)/2, (v/16-u/32)/2,
            TerrainChunkCache.ChunkWidth, TerrainChunkCache.ChunkHeight);
        return Render(map,terrain,camera,phase,1,target:target,transparentBackground:transparentBackground,
            pressureTerrain:pressureTerrain,desktopPhase:phase);
    }

    internal static Raster Render(WorldMap map,EgfArchive terrain,WorldCamera? camera,int animationFrame,double scale,Raster? target=null,TerrainFrameCache? cache=null,TerrainChunkCache? chunks=null,bool transparentBackground=false,bool pressureTerrain=false,IReadOnlyDictionary<(int X,int Y),int>? pressureFrames=null,int? desktopPhase=null)
    {
        // Isometric projection: each tile spans 64 by 32 pixels.
        var width = camera?.Width ?? Math.Min(2048,(map.Width+map.Height)*32+64);
        var height = camera?.Height ?? Math.Min(1536,(map.Width+map.Height)*16+320);
        if(target is not null && (target.Width!=width || target.Height!=height || target.Rgba.Length!=checked(width*height*4)))throw new ArgumentException("Frame buffer dimensions do not match the viewport.",nameof(target));
        var pixels = target?.Rgba ?? new byte[checked(width*height*4)];
        var centerX = (camera?.X ?? (map.Width-1)/2.0); var centerY = (camera?.Y ?? (map.Height-1)/2.0);
        var phase=desktopPhase??(int)((uint)animationFrame%4);
        var key=new TerrainFrameCache.Key(map,terrain,centerX,centerY,width,height,scale,phase,transparentBackground,pressureTerrain);
        if(cache?.TryCopy(key,pixels)==true)return target??new(width,height,pixels);
        MemoryMarshal.Cast<byte,uint>(pixels).Fill(transparentBackground?0u:BitConverter.IsLittleEndian?0xff201911u:0x111920ffu);
        var chunked=scale==1 && chunks?.Compose(map,terrain,centerX,centerY,width,height,
            phase,pixels,transparentBackground:transparentBackground,pressure:pressureTerrain)==true;
        if(chunked)
        {
            // Original projection truncates toward zero. Only sprites crossing
            // the top/left axes differ from canonical floor translation; redraw
            // these narrow strips with the exact original per-tile arithmetic.
            var background=transparentBackground?0u:BitConverter.IsLittleEndian?0xff201911u:0x111920ffu;
            var words=MemoryMarshal.Cast<byte,uint>(pixels);
            words[..(width*Math.Min(height,16))].Fill(background);
            for(var row=16;row<height;row++)words.Slice(row*width,Math.Min(width,32)).Fill(background);
        }
        var tiles = WorldRenderPlan.For(map).Terrain;
        var window=TerrainWindow.For(map.Width,map.Height,centerX,centerY,width,height,scale);
        if(window.Empty){cache?.Capture(key,pixels);return target??new(width,height,pixels);}
        for(var diagonal=window.MinX+window.MinY;diagonal<=window.MaxX+window.MaxY;diagonal++)
        for(var y=Math.Max(window.MinY,diagonal-window.MaxX);y<=Math.Min(window.MaxY,diagonal-window.MinX);y++)
        {
            var x=diagonal-y;
            var graphic = tiles.GetValueOrDefault((x,y),map.FillTile);
            if (graphic == 0) continue;
            var px = (int)(width/2.0 + ((x-centerX)-(y-centerY))*32)-32;
            var py = (int)(height/2.0 + ((x-centerX)+(y-centerY))*16)-16;
            if (scale==1 && (px+64 <= 0 || py+32 <= 0 || px >= width || py >= height)) continue;
            if(chunked && px>=32 && py>=16)continue;
            var tile = terrain.Bitmap(graphic);
            var sourceX=pressureTerrain && map.FootprintKindForGraphic(graphic)==3
                ?Math.Min(pressureFrames?.GetValueOrDefault((x,y))??0,Math.Max(0,tile.Width/64-1))*64
                :FrameSource(tile.Width,phase);
            if(chunked)
            {
                Blit(pixels,width,height,tile,px,py,sourceX:sourceX,clipRight:32);
                Blit(pixels,width,height,tile,px,py,sourceX:sourceX,clipLeft:32,clipBottom:16);
            }
            else Blit(pixels,width,height,tile,px,py,sourceX:sourceX,scale:scale);
        }
        cache?.Capture(key,pixels);
        return target??new(width,height,pixels);
    }
    internal static int FrameSource(int width,int phase)=>width switch
    {
        256=>(phase&3)*64,
        257 when phase>=4=>((phase>>2)-1)*64,
        _=>0
    };
}

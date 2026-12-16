namespace Endless.Apple.World;

/// <summary>Conservative bounds over consecutive depth-ordered scenery; never reorders drawing.</summary>
internal sealed class SceneryViewportIndex
{
    private const int BlockSize=32;
    private readonly record struct Block(int Start,int End,int Left,int Top,int Right,int Bottom);
    private readonly Block[] blocks;
    internal SceneryViewportIndex(PreparedScenery[] entries)
    {
        blocks=new Block[(entries.Length+BlockSize-1)/BlockSize];
        for(var i=0;i<blocks.Length;i++)
        {
            var start=i*BlockSize;var end=Math.Min(start+BlockSize,entries.Length);
            var left=int.MaxValue;var top=int.MaxValue;var right=int.MinValue;var bottom=int.MinValue;
            void Include(PreparedScenery e)
            {
                if(e.Sprite is not {} sprite)return;
                var x=(e.Tile.X-e.Tile.Y)*32+e.Left;var y=(e.Tile.X+e.Tile.Y)*16+e.Top;
                left=Math.Min(left,x);top=Math.Min(top,y);right=Math.Max(right,x+e.Width);bottom=Math.Max(bottom,y+sprite.Height);
            }
            for(var j=start;j<end;j++){Include(entries[j]);if(entries[j].Resource is {} r)Include(r.Active);}
            blocks[i]=new(start,end,left,top,right,bottom);
        }
    }
    internal void Select(PreparedScenery[] entries,WorldCamera camera,double scale,List<PreparedScenery> output)
    {
        output.Clear();
        // Project truncates toward zero before scaling. Two source pixels conservatively
        // cover its rounding at either side of zero and the later raster edge rounding.
        var x=camera.Width/2.0-(camera.X-camera.Y)*32;
        var y=camera.Height/2.0-(camera.X+camera.Y)*16;
        var left=camera.Width/2.0-camera.Width/(2*scale)-x-2;
        var right=camera.Width/2.0+camera.Width/(2*scale)-x+2;
        var top=camera.Height/2.0-camera.Height/(2*scale)-y-2;
        var bottom=camera.Height/2.0+camera.Height/(2*scale)-y+2;
        foreach(var b in blocks)
        {
            if(b.Left>b.Right || b.Left>right || b.Right<left || b.Top>bottom || b.Bottom<top)continue;
            for(var i=b.Start;i<b.End;i++)output.Add(entries[i]);
        }
    }
}

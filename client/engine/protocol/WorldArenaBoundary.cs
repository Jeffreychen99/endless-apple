namespace Endless.Apple.Protocol;

public readonly record struct WorldArenaBoundary(int X,int Y,int Graphic);

public sealed partial class RechargedWorldState
{
    private static readonly IReadOnlyList<WorldArenaBoundary>[] arenaLayouts=[[],Layout(13,true),Layout(34,false),Layout(54,true)];
    private int arenaLayout;
    public IReadOnlyList<WorldArenaBoundary> ArenaBoundaries=>arenaLayouts[arenaLayout];

    // Windows 53947c..5397b8 replaces the whole overlay on raw 231/78.
    // The first char is read but does not select a layout.
    private bool ReceiveArenaLayout(ReadOnlySpan<byte> body)
    {
        if(body.Length!=2)return false;
        try
        {
            _=EoWire.Number(body[..1]);
            int mode=EoWire.Number(body[1..]);
            if(mode>=arenaLayouts.Length)return false;
            arenaLayout=mode;return true;
        }
        catch(InvalidDataException){return false;}
    }
    private static IReadOnlyList<WorldArenaBoundary> Layout(int left,bool sides)
    {
        const int top=31,bottom=36,width=5;
        int right=left+width;
        List<WorldArenaBoundary> tiles=[new(left,top,11),new(right,top,10),new(left,bottom,8),new(right,bottom,9)];
        if(sides)for(int y=top+1;y<bottom;y++)
        {tiles.Add(new(right,y,13));tiles.Add(new(left,y,13));}
        for(int x=left+1;x<right;x++)
        {tiles.Add(new(x,bottom,12));tiles.Add(new(x,top,12));}
        return tiles.AsReadOnly();
    }
}

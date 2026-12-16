namespace Endless.Apple.World;

/// <summary>Visible actor and door pixels for one rendered frame, including scenery occlusion.</summary>
public sealed class WorldPicking
{
    private int[] pixels = [];
    public int Width { get; private set; }
    public int Height { get; private set; }
    public void Reset(int width,int height)
    {
        if(width is <1 or >2048 || height is <1 or >1536)throw new ArgumentOutOfRangeException(nameof(width));
        Width=width;Height=height;
        if(pixels.Length!=width*height)pixels=new int[width*height];
        else Array.Clear(pixels);
    }
    public void Set(int x,int y,int actorId)
    {
        if((uint)x<(uint)Width && (uint)y<(uint)Height)pixels[y*Width+x]=actorId;
    }
    private int TargetAt(double x,double y)
        => double.IsFinite(x) && double.IsFinite(y) && x>=0 && y>=0 && x<Width && y<Height
            ? pixels[(int)y*Width+(int)x] : 0;
    public int ActorAt(double x,double y) => Math.Max(0,TargetAt(x,y));
    public static int NpcTarget(int id) => -(65537+id);
    public int? NpcAt(double x,double y) => TargetAt(x,y) is var value && value < -65536 && value>=-131072 ? -value-65537 : null;
    public static int LockerTarget(int x,int y)=>DoorTarget(x,y)-131072;
    public (int X,int Y)? LockerAt(double x,double y)
    {
        var value=TargetAt(x,y);
        if(value>=-131072 || value < -196608)return null;
        var tile=-value-131073;return(tile%256,tile/256);
    }
    public static int ObjectTarget(int x,int y)=>DoorTarget(x,y)-196608;
    public (int X,int Y)? ObjectAt(double x,double y)
    {
        var value=TargetAt(x,y);
        if(value>=-196608 || value < -262144)return null;
        var tile=-value-196609;return(tile%256,tile/256);
    }
    public static int DoorTarget(int x,int y)
    {
        if(x is <0 or >249 || y is <0 or >249)throw new ArgumentOutOfRangeException(nameof(x));
        return -(1+y*256+x);
    }
    public (int X,int Y)? DoorAt(double x,double y)
    {
        var value=TargetAt(x,y);
        if(value>=0 || value < -65536)return null;
        var tile=-value-1;return(tile%256,tile/256);
    }
}

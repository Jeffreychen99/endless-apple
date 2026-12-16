using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Verified current mode4 sleeping presentation; other packed modes remain opaque.</summary>
public sealed class NpcStatusArtwork
{
    private readonly Raster?[] sleep=new Raster?[4];
    public Raster? AvailableQuest {get;}
    internal Raster? Sheet {get;}
    public NpcStatusArtwork(Raster? sheet)
    {
        if(sheet is null || sheet.Width!=201 || sheet.Height!=65)return;
        Sheet=sheet;
        var marker=new byte[9*12*4];
        for(var row=0;row<12;row++)Array.Copy(sheet.Rgba,((24+row)*sheet.Width+159)*4,marker,row*9*4,9*4);
        AvailableQuest=new(9,12,marker);
        // Current445ed0:24px cells at(1+25*frame,15). Gutter/index
        // pixels stay outside the crop; original black key remains transparent.
        for(var frame=0;frame<4;frame++)
        {
            var rgba=new byte[24*24*4];
            for(var row=0;row<24;row++)Array.Copy(sheet.Rgba,((15+row)*sheet.Width+1+25*frame)*4,rgba,row*24*4,24*4);
            sleep[frame]=new(24,24,rgba);
        }
    }
    public Raster? SleepingFrame(int frame)=>frame is >=0 and <4?sleep[frame]:null;
    public static int FrameAt(long age)=>age<0?0:(int)(age/300%4);
    public static bool AlternateIdleFrame(int style,long age)=>style==1 && age>=0 && age/100%5>=2;
    // Current6ea61d..6ea664 fills pose9 from base+18(front)/+19(rear).
    public static int SleepingBodyGraphic(int graphic,int direction)=>graphic is >0 and <=1600 && direction is >=0 and <=3
        ?(graphic-1)*40+1+(direction is 1 or 2?19:18):0;
}

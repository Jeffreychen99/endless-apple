namespace Endless.Apple.World;

public sealed partial class SpeechOverlay
{
    // Recharged 0.4.59 creates a translucent rounded surface, then draws
    // the opaque text and outline. The named row has its own COLORREF.
    private const byte DesktopSpeechInk=0x10;
    private const byte DesktopSpeechFillAlpha=160;
    private static readonly Raster DesktopTail=CreateDesktopTail();

    private static Bubble BuildDesktop(string message,string? name,DesktopSpeechName palette,int viewportWidth,double density)
    {
        var font=DesktopPixelFont.Instance;
        var lines=font.Wrap(message,150,6);
        var hasName=!string.IsNullOrWhiteSpace(name);
        var textWidth=Math.Max(lines.Max(font.Width),hasName?font.Width(name!):0);
        var bodyWidth=textWidth+15;
        var bodyHeight=(lines.Length+(hasName?1:0))*font.LineHeight+9;
        var body=new Raster(bodyWidth,bodyHeight,new byte[bodyWidth*bodyHeight*4]);
        for(var y=0;y<bodyHeight;y++)
        for(var x=0;x<bodyWidth;x++)
        {
            if(!InDesktopBody(x,y,bodyWidth,bodyHeight))continue;
            var border=!InDesktopBody(x-1,y,bodyWidth,bodyHeight) || !InDesktopBody(x+1,y,bodyWidth,bodyHeight)
                || !InDesktopBody(x,y-1,bodyWidth,bodyHeight) || !InDesktopBody(x,y+1,bodyWidth,bodyHeight);
            SetDesktopPixel(body,x,y,border);
        }
        var yText=5;
        if(hasName)
        {
            var nameColor=palette switch
            {
                DesktopSpeechName.Red=>0x101096,
                DesktopSpeechName.Party=>0x109610,
                DesktopSpeechName.Blue=>0x961010,
                DesktopSpeechName.Npc=>0xaa0f78,
                DesktopSpeechName.Player=>0x787e1e,
                DesktopSpeechName.Gold=>0x46f0ff,
                _=>0x214561
            };
            font.Draw(body,name!,7,yText,nameColor);yText+=font.LineHeight;
        }
        foreach(var line in lines){font.Draw(body,line,7,yText,DesktopSpeechInk*0x010101);yText+=font.LineHeight;}
        return ScaleBubble(body,DesktopTail,viewportWidth,density);
    }

    private static bool InDesktopBody(int x,int y,int width,int height)
    {
        if((uint)x>=width || (uint)y>=height)return false;
        const int diameter=10;
        var radius=diameter/2;
        var dx=Math.Max(0,radius-Math.Min(x,width-1-x));
        var dy=Math.Max(0,radius-Math.Min(y,height-1-y));
        return dx*dx+dy*dy<=radius*radius;
    }

    private static Raster CreateDesktopTail()
    {
        var tail=new Raster(5,5,new byte[5*5*4]);
        ReadOnlySpan<int> widths=[5,5,3,3,1];
        for(var y=0;y<widths.Length;y++)
        {
            var half=widths[y]/2;
            for(var x=2-half;x<=2+half;x++)SetDesktopPixel(tail,x,y,x==2-half || x==2+half);
        }
        return tail;
    }

    private static void SetDesktopPixel(Raster raster,int x,int y,bool border)
    {
        var index=(y*raster.Width+x)*4;
        raster.Rgba[index]=raster.Rgba[index+1]=raster.Rgba[index+2]=border?DesktopSpeechInk:(byte)255;
        raster.Rgba[index+3]=border?(byte)255:DesktopSpeechFillAlpha;
    }
}

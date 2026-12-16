using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public readonly record struct WorldSpeechPlacement(int SpeakerId,WorldSpeech Speech,int X,int HeadY,int Gap,int ViewportWidth,int ViewportHeight,bool IsNpc=false,string? SpeakerName=null);
public enum DesktopSpeechName { Dark=0, Red=1, Party=2, Blue=3, Npc=4, Player=5, Gold=6 }
public readonly record struct SpeechLayout(Raster Body,Raster Tail,int Left,int Top,int TailLeft,int TailTop);

/// <summary>Session-owned, bounded cache. Positions move; text/art only rebuild on message or viewport changes.</summary>
public sealed partial class SpeechOverlay
{
    public const int CacheLimit=64;
    private static readonly Lazy<Raster[]> Pieces=new(LoadPieces);
    private readonly record struct Bubble(Raster Body,Raster Tail);
    private readonly Dictionary<(WorldSpeech Speech,int Width,double Density,string? Name,DesktopSpeechName? Desktop),Bubble> cache=[];
    private readonly Queue<(WorldSpeech Speech,int Width,double Density,string? Name,DesktopSpeechName? Desktop)> order=[];
    public int CachedCount=>cache.Count;
    public int RasterBuilds {get;private set;}
    private static Raster[] LoadPieces()
    {
        using var stream=typeof(SpeechOverlay).Assembly.GetManifestResourceStream("DesktopSpeechPieces")!;
        using var reader=new BinaryReader(stream);
        if(new string(reader.ReadChars(4))!="SBP1")throw new InvalidDataException("Invalid desktop balloon artwork.");
        return Enumerable.Range(0,10).Select(_=>
        {var w=reader.ReadUInt16();var h=reader.ReadUInt16();return new Raster(w,h,reader.ReadBytes(w*h*4));}).ToArray();
    }
    public void Draw(Raster target,WorldSpeech speech,int x,int bottom,double? pixelDensity=null)
    {
        if(Layout(target.Width,target.Height,speech,x,bottom,pixelDensity) is not {} layout)return;
        Copy(target,layout.Body,layout.Left,layout.Top);Copy(target,layout.Tail,layout.TailLeft,layout.TailTop);
    }
    public SpeechLayout? Layout(int width,int height,WorldSpeech speech,int x,int bottom,double? pixelDensity=null,string? speakerName=null,DesktopSpeechName? desktopName=null)
    {
        // Do not pull off-screen speakers' balloons into the viewport.
        if(width<32 || height<32 || x<0 || x>=width || bottom<0 || bottom>=height)return null;
        var density=pixelDensity??width/320.0;
        if(!double.IsFinite(density) || density<=0)return null;
        if(string.IsNullOrWhiteSpace(speakerName) && desktopName is not null)desktopName=DesktopSpeechName.Dark;
        var key=(speech,width,density,speakerName,desktopName);
        if(!cache.TryGetValue(key,out var bubble))
        {
            bubble=desktopName is {} palette?BuildDesktop(speech.Message,speakerName,palette,width,density):
                Build(string.IsNullOrWhiteSpace(speakerName)?speech.Message:$"{speakerName}: {speech.Message}",width,density);
            RasterBuilds++;
            if(cache.Count==CacheLimit)cache.Remove(order.Dequeue());
            cache.Add(key,bubble);order.Enqueue(key);
        }
        var body=bubble.Body;var tail=bubble.Tail;
        var left=Math.Clamp(x-body.Width/2,2,Math.Max(2,width-body.Width-2));
        var top=Math.Max(2,bottom-body.Height-tail.Height);
        var tailLeft=desktopName.HasValue?left+(body.Width-tail.Width)/2:
            Math.Clamp(x-tail.Width/2,left+Math.Max(1,(int)(9*density)),Math.Max(left+1,left+body.Width-Math.Max(1,(int)(10*density))));
        return new(body,tail,left,top,tailLeft,top+body.Height-1);
    }
    private static Bubble Build(string message,int viewportWidth,double density)
    {
        var font=DesktopPixelFont.Instance;var lines=font.Wrap(message,150);
        var textWidth=Math.Max(12,lines.Max(font.Width));var height=lines.Length*font.LineHeight;
        var body=new Raster(textWidth+19,height+8,new byte[(textWidth+19)*(height+8)*4]);var pieces=Pieces.Value;
        // Original nine pieces; repeat quiet centers instead of stretching corners.
        Tile(pieces[0],0,0,9,4);Tile(pieces[1],9,0,textWidth,4);Tile(pieces[2],9+textWidth,0,10,4);
        Tile(pieces[3],0,4,9,height);Tile(pieces[4],9,4,textWidth,height);Tile(pieces[5],9+textWidth,4,9,height);
        Tile(pieces[6],0,4+height,9,4);Tile(pieces[7],9,4+height,textWidth,4);Tile(pieces[8],9+textWidth,4+height,9,4);
        for(var i=0;i<lines.Length;i++)font.Draw(body,lines[i],9,4+i*font.LineHeight);
        var tail=pieces[9];
        return ScaleBubble(body,tail,viewportWidth,density);
        void Tile(Raster piece,int left,int top,int w,int h)
        {
            for(var y=0;y<h;y++)for(var x=0;x<w;x++)
            {
                var source=(y%piece.Height*piece.Width+x%piece.Width)*4;
                piece.Rgba.AsSpan(source,4).CopyTo(body.Rgba.AsSpan(((top+y)*body.Width+left+x)*4,4));
            }
        }
    }
    private static Bubble ScaleBubble(Raster body,Raster tail,int viewportWidth,double density)=>
        new(Scale(body,Math.Min(viewportWidth-4,Math.Max(1,(int)Math.Round(body.Width*density))),Math.Max(1,(int)Math.Round(body.Height*density))),
            Scale(tail,Math.Max(1,(int)Math.Round(tail.Width*density)),Math.Max(1,(int)Math.Round(tail.Height*density))));

    // Area coverage retains thin original glyph strokes when a high zoom uses a
    // smaller framebuffer. Integer enlargements preserve the exact source pixels.
    private static Raster Scale(Raster source,int width,int height)
    {
        if(width==source.Width && height==source.Height)return source;
        var result=new Raster(width,height,new byte[width*height*4]);
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var index=(y*width+x)*4;
            if(width>=source.Width && height>=source.Height)
            {var p=(y*source.Height/height*source.Width+x*source.Width/width)*4;source.Rgba.AsSpan(p,4).CopyTo(result.Rgba.AsSpan(index,4));continue;}
            var x0=x*source.Width/(double)width;var x1=(x+1)*source.Width/(double)width;
            var y0=y*source.Height/(double)height;var y1=(y+1)*source.Height/(double)height;
            double alpha=0,red=0,green=0,blue=0;
            for(var sy=(int)y0;sy<Math.Ceiling(y1);sy++)for(var sx=(int)x0;sx<Math.Ceiling(x1);sx++)
            {
                var weight=(Math.Min(x1,sx+1)-Math.Max(x0,sx))*(Math.Min(y1,sy+1)-Math.Max(y0,sy));
                var p=(sy*source.Width+sx)*4;var a=source.Rgba[p+3]*weight;alpha+=a;
                red+=source.Rgba[p]*a;green+=source.Rgba[p+1]*a;blue+=source.Rgba[p+2]*a;
            }
            if(alpha==0)continue;
            result.Rgba[index]=(byte)(red/alpha);result.Rgba[index+1]=(byte)(green/alpha);result.Rgba[index+2]=(byte)(blue/alpha);
            result.Rgba[index+3]=(byte)Math.Clamp(alpha/((x1-x0)*(y1-y0)),0,255);
        }
        return result;
    }
    private static void Copy(Raster target,Raster image,int left,int top)
    {
        for(var y=Math.Max(0,-top);y<Math.Min(image.Height,target.Height-top);y++)for(var x=Math.Max(0,-left);x<Math.Min(image.Width,target.Width-left);x++)
        {
            var source=(y*image.Width+x)*4;var alpha=image.Rgba[source+3];if(alpha==0)continue;
            var dest=((top+y)*target.Width+left+x)*4;
            for(var c=0;c<3;c++)target.Rgba[dest+c]=(byte)((image.Rgba[source+c]*alpha+target.Rgba[dest+c]*(255-alpha)+127)/255);
        }
    }
}

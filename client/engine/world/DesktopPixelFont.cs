using System.Text;

namespace Endless.Apple.World;

/// <summary>Retained desktop sans_11px glyph pixels, packed by build-world-speech.py.</summary>
internal sealed class DesktopPixelFont
{
    private sealed record Glyph(int Advance,int Width,int Height,int X,int Y,ushort[] Rows);
    public static DesktopPixelFont Instance {get;}=new();
    private readonly Glyph[] glyphs=new Glyph[256];
    public int LineHeight {get;}
    private DesktopPixelFont()
    {
        using var stream=typeof(DesktopPixelFont).Assembly.GetManifestResourceStream("DesktopPixelFont")!;
        using var reader=new BinaryReader(stream);
        if(new string(reader.ReadChars(4))!="DPF1")throw new InvalidDataException("Invalid desktop font.");
        var count=reader.ReadUInt16();LineHeight=reader.ReadUInt16();
        for(var i=0;i<count;i++)
        {
            var id=reader.ReadUInt16();var advance=reader.ReadByte();var width=reader.ReadByte();var height=reader.ReadByte();
            var x=reader.ReadSByte();var y=reader.ReadSByte();var rows=new ushort[height];
            for(var row=0;row<height;row++)rows[row]=reader.ReadUInt16();
            glyphs[id]=new(advance,width,height,x,y,rows);
        }
    }
    private Glyph Get(char c)=>c<256 && glyphs[c] is {} glyph?glyph:glyphs['?'];
    public int Width(string text)
    {
        var width=0;
        foreach(var c in text)width+=Get(c).Advance;
        return width;
    }
    public string[] Wrap(string text,int width,int maxLines=4)
    {
        var clipped=text.Length>160;var input=text[..Math.Min(160,text.Length)];
        var lines=new List<string>();var line=new StringBuilder();var used=0;var lastSpace=-1;
        for(var i=0;i<input.Length;i++)
        {
            var c=input[i];var advance=Get(c).Advance;
            if(used+advance>width && line.Length>0)
            {
                if(lastSpace>0)
                {
                    var tail=line.ToString()[(lastSpace+1)..];lines.Add(line.ToString()[..lastSpace]);line.Clear();line.Append(tail);used=Width(tail);
                }
                else {lines.Add(line.ToString());line.Clear();used=0;}
                lastSpace=-1;
                if(used+advance>width && line.Length>0){lines.Add(line.ToString());line.Clear();used=0;}
                if(lines.Count>=maxLines){if(lines.Count>maxLines)lines.RemoveRange(maxLines,lines.Count-maxLines);clipped=true;break;}
            }
            if(c==' ' && line.Length==0)continue;
            line.Append(c);used+=advance;if(c==' ')lastSpace=line.Length-1;
        }
        if(line.Length>0 && lines.Count<maxLines)lines.Add(line.ToString().TrimEnd());
        if(lines.Count==0)lines.Add("");
        if(clipped)
        {
            var last=lines[^1];while(last.Length>0 && Width(last+"...")>width)last=last[..^1];
            lines[^1]=last.TrimEnd()+"...";
        }
        return lines.ToArray();
    }
    public void Draw(Raster target,string text,int left,int top,int colorRef=0)
    {
        foreach(var c in text)
        {
            var g=Get(c);
            for(var y=0;y<g.Height;y++)for(var x=0;x<g.Width;x++)
            {
                if((g.Rows[y]&(1<<x))==0)continue;
                var dx=left+g.X+x;var dy=top+g.Y+y;
                if(dx<0 || dy<0 || dx>=target.Width || dy>=target.Height)continue;
                var index=(dy*target.Width+dx)*4;
                target.Rgba[index]=(byte)colorRef;target.Rgba[index+1]=(byte)(colorRef>>8);
                target.Rgba[index+2]=(byte)(colorRef>>16);target.Rgba[index+3]=255;
            }
            left+=g.Advance;
        }
    }
}

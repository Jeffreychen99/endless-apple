using System.Text;

namespace Endless.Apple.Protocol;

/// <summary>Strict, allocation-free cursor over a verified EO packet or asset layout.</summary>
public ref struct EoSpanReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> data=data;
    public int Position {get;private set;}
    public int Remaining=>data.Length-Position;
    public ReadOnlySpan<byte> ReadBytes(int length)
    {
        if(length<0 || length>Remaining)throw new InvalidDataException("Truncated EO data.");
        var value=data.Slice(Position,length);Position+=length;return value;
    }
    public int ReadNumber(int width)
    {
        // Validate before advancing, so a refused field leaves the cursor unchanged.
        if(width is <1 or >4 || width>Remaining)throw new InvalidDataException("Invalid or truncated EO number.");
        var value=EoWire.Number(data.Slice(Position,width));Position+=width;return value;
    }
    public string ReadLatin1(int length)=>Encoding.Latin1.GetString(ReadBytes(length));
    public void Skip(int length)=>ReadBytes(length);
    public void EnsureEnd()
    {if(Remaining!=0)throw new InvalidDataException("Unexpected EO data suffix.");}
}

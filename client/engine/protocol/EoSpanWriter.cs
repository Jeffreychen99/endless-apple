namespace Endless.Apple.Protocol;

/// <summary>Bounded packet builder for layouts whose size is known before writing.</summary>
public ref struct EoSpanWriter(Span<byte> data)
{
    private readonly Span<byte> data=data;
    public int Position {get;private set;}
    public int Remaining=>data.Length-Position;
    public void WriteNumber(int value,int width)
    {
        if(width is <1 or >4 || width>Remaining)throw new ArgumentException("Invalid or insufficient EO number space.");
        EoWire.WriteNumber(value,data.Slice(Position,width));Position+=width;
    }
    public void WriteBytes(ReadOnlySpan<byte> value)
    {
        if(value.Length>Remaining)throw new ArgumentException("Insufficient EO buffer space.");
        value.CopyTo(data[Position..]);Position+=value.Length;
    }
    public void EnsureEnd()
    {if(Remaining!=0)throw new InvalidOperationException("Incomplete EO output.");}
}

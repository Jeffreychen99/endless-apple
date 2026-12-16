using System.Text;

namespace Endless.Apple.Protocol;

/// <summary>Immutable current-server item identity, retaining all eight variant bytes.</summary>
public sealed record ItemDescriptor
{
    internal static readonly ItemDescriptor Empty=Parse([1,1,1,1,1,1,1,1,1,1]);
    private readonly string encoded;
    public int ItemId { get; }
    // 0459 672bdb..672ca9: descriptor byte six is biased by one;
    // its low two decoded bits are the item-specific element.
    public int ElementVariant=>(encoded[6]-1)&3;
    public bool IsPlain=>encoded.AsSpan(2).IndexOfAnyExcept((char)1,(char)254)<0;
    private ItemDescriptor(ReadOnlySpan<byte> bytes)
    {
        ItemId=EoWire.Number(bytes[..2]);
        encoded=Encoding.Latin1.GetString(bytes);
    }
    public static ItemDescriptor Parse(ReadOnlySpan<byte> bytes)
    {
        // Official 0x66b023 reads the ID short; 0x66b049 onward reads eight
        // variant chars. 0x66ae58 writes the same ten-byte descriptor for actions.
        if(bytes.Length!=10)throw new InvalidDataException("Unsupported item descriptor.");
        for(var i=2;i<10;i++)if(bytes[i] is 0 or 255)
            throw new InvalidDataException("Invalid item variant byte.");
        return new(bytes);
    }
    public byte[] ToArray()=>Encoding.Latin1.GetBytes(encoded);
    public override string ToString()=>$"Item {ItemId}";
}

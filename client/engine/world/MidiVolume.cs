using System.Buffers.Binary;
namespace Endless.Apple.World;

/// <summary>Scale GM channel volume without changing notes, tempo or track timing.</summary>
public static class MidiVolume
{
    public static byte[] Apply(ReadOnlySpan<byte> source,float volume)
    {
        if(source.Length is <14 or >2_000_000 || !source[..4].SequenceEqual("MThd"u8))throw new InvalidDataException("Invalid MIDI header.");
        var header=Read32(source[4..]);
        if(header is <6 or >1024 || header>source.Length-8)throw new InvalidDataException("Invalid MIDI header size.");
        var tracks=BinaryPrimitives.ReadUInt16BigEndian(source[10..]);
        if(tracks is <1 or >256 || BinaryPrimitives.ReadUInt16BigEndian(source[8..])>1)throw new InvalidDataException("Unsupported MIDI format.");
        volume=float.IsFinite(volume)?Math.Clamp(volume,0,1):0;
        using var output=new MemoryStream();output.Write(source[..(8+header)]);var position=8+header;Span<byte> count=stackalloc byte[4];
        for(var track=0;track<tracks;track++)
        {
            if(source.Length-position<8 || !source.Slice(position,4).SequenceEqual("MTrk"u8))throw new InvalidDataException("Missing MIDI track.");
            var length=Read32(source[(position+4)..]);position+=8;
            if(length>source.Length-position)throw new InvalidDataException("Truncated MIDI track.");
            var data=source.Slice(position,length);position+=length;using var body=new MemoryStream();
            if(track==0)for(var channel=0;channel<16;channel++)body.Write([0,(byte)(0xb0+channel),7,Scale(100)]);
            var offset=0;byte running=0;
            while(offset<data.Length)
            {
                CopyVariable(data,ref offset,body);
                if(offset>=data.Length)throw new InvalidDataException("Missing MIDI event.");
                var status=data[offset]>=128?data[offset++]:running;
                if(status<128)throw new InvalidDataException("Invalid MIDI running status.");
                body.WriteByte(status);
                if(status==255)
                {
                    running=0;if(offset>=data.Length)throw new InvalidDataException("Missing MIDI meta type.");
                    body.WriteByte(data[offset++]);var size=CopyVariable(data,ref offset,body);Copy(data,ref offset,size,body);
                }
                else if(status is 240 or 247)
                {
                    running=0;var size=CopyVariable(data,ref offset,body);
                    var reset=size>=5 && size<=data.Length-offset && data[offset]==126 && data[offset+2]==9 && data[offset+3] is 1 or 3;
                    Copy(data,ref offset,size,body);
                    if(reset)for(var channel=0;channel<16;channel++)body.Write([0,(byte)(0xb0+channel),7,Scale(100)]);
                }
                else if(status<240)
                {
                    running=status;var size=(status&240) is 192 or 208?1:2;
                    if(offset>data.Length-size)throw new InvalidDataException("Truncated MIDI event.");
                    for(var i=0;i<size;i++)if(data[offset+i]>=128)throw new InvalidDataException("Invalid MIDI value.");
                    body.WriteByte(data[offset]);if(size==2)body.WriteByte((status&240)==176 && data[offset]==7?Scale(data[offset+1]):data[offset+1]);
                    if((status&240)==176 && data[offset]==121)body.Write([0,status,7,Scale(100)]);
                    offset+=size;
                }
                else throw new InvalidDataException("Unsupported MIDI event.");

            }
            output.Write("MTrk"u8);BinaryPrimitives.WriteInt32BigEndian(count,(int)body.Length);output.Write(count);body.Position=0;body.CopyTo(output);
        }
        if(position!=source.Length)throw new InvalidDataException("Trailing MIDI data.");
        return output.ToArray();
        byte Scale(int value)=>(byte)Math.Clamp((int)Math.Round(value*volume),0,127);
    }
    private static void Copy(ReadOnlySpan<byte> data,ref int offset,int size,Stream output)
    {if(size<0 || size>data.Length-offset)throw new InvalidDataException("Truncated MIDI data.");output.Write(data.Slice(offset,size));offset+=size;}
    private static int Read32(ReadOnlySpan<byte> data)
    {var value=BinaryPrimitives.ReadUInt32BigEndian(data);if(value>int.MaxValue)throw new InvalidDataException("MIDI chunk too large.");return (int)value;}
    private static int CopyVariable(ReadOnlySpan<byte> data,ref int offset,Stream output)
    {
        var value=0;
        for(var i=0;i<4 && offset<data.Length;i++){var b=data[offset++];output.WriteByte(b);value=(value<<7)|(b&127);if(b<128)return value;}
        throw new InvalidDataException("Invalid MIDI variable length.");
    }
}

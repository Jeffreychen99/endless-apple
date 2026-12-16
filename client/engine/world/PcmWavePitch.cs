using System.Buffers.Binary;

namespace Endless.Apple.World;

/// <summary>Validated PCM header adjustment; audio samples and chunk layout are unchanged.</summary>
public static class PcmWavePitch
{
    public static bool TrySetSampleRate(Span<byte> wave,int frequency)
    {
        if(frequency<=0 || wave.Length<12 || !wave[..4].SequenceEqual("RIFF"u8)
            || !wave.Slice(8,4).SequenceEqual("WAVE"u8))return false;
        var declared=BinaryPrimitives.ReadUInt32LittleEndian(wave[4..]);
        if(declared<4 || declared>wave.Length-8)return false;
        var end=(int)declared+8;
        for(int offset=12;offset<=end-8;)
        {
            var length=BinaryPrimitives.ReadUInt32LittleEndian(wave[(offset+4)..]);
            if(length>end-offset-8)return false;
            if(wave.Slice(offset,4).SequenceEqual("fmt "u8))
            {
                if(length<16)return false;
                var format=wave.Slice(offset+8,(int)length);
                if(BinaryPrimitives.ReadUInt16LittleEndian(format)!=1)return false;
                var block=BinaryPrimitives.ReadUInt16LittleEndian(format[12..]);
                var byteRate=(long)frequency*block;
                if(block==0 || byteRate>uint.MaxValue)return false;
                // Do not mutate anything until the whole adjustment is validated.
                BinaryPrimitives.WriteUInt32LittleEndian(format[4..],(uint)frequency);
                BinaryPrimitives.WriteUInt32LittleEndian(format[8..],(uint)byteRate);
                return true;
            }
            var advance=8L+length+(length&1);
            if(advance>end-offset)return false;
            offset+=(int)advance;
        }
        return false;
    }
}

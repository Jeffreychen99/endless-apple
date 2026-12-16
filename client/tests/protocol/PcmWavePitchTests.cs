using System.Buffers.Binary;
using Endless.Apple.World;

internal static class PcmWavePitchTests
{
    public static int Run(string? root=null)
    {
        int checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("PCM pitch: "+why);checks++;}
        byte[] Fixture(bool odd=false)
        {
            using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
            writer.Write("RIFF"u8);writer.Write(0);writer.Write("WAVE"u8);
            if(odd){writer.Write("JUNK"u8);writer.Write(1);writer.Write((byte)7);writer.Write((byte)0);}
            writer.Write("fmt "u8);writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)2);
            writer.Write(22050);writer.Write(88200);writer.Write((ushort)4);writer.Write((ushort)16);
            writer.Write("data"u8);writer.Write(4);writer.Write(0x12345678);
            var result=stream.ToArray();BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4),result.Length-8);return result;
        }
        foreach(var odd in new[]{false,true})
        {
            var bytes=Fixture(odd);var before=(byte[])bytes.Clone();var fmt=odd?30:20;
            Check(PcmWavePitch.TrySetSampleRate(bytes,44100),"valid PCM with optional odd chunk");
            Check(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(fmt+4))==44100,"sample rate");
            Check(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(fmt+8))==176400,"byte rate");
            before.AsSpan(fmt+4,8).CopyTo(bytes.AsSpan(fmt+4));
            Check(bytes.AsSpan().SequenceEqual(before),"sample data and all other metadata unchanged");
        }
        foreach(var mutate in new Action<byte[]>[]{b=>b[0]=0,b=>b[20]=3,b=>b[32]=0,
            b=>BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16),uint.MaxValue),
            b=>BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4),uint.MaxValue)})
        {
            var bytes=Fixture();mutate(bytes);var before=(byte[])bytes.Clone();
            Check(!PcmWavePitch.TrySetSampleRate(bytes,44100),"malformed or unsupported rejected");
            Check(bytes.AsSpan().SequenceEqual(before),"rejection is nonmutating");
        }
        foreach(var rate in new[]{0,-1,int.MaxValue})
        {
            var bytes=Fixture();var before=(byte[])bytes.Clone();
            Check(!PcmWavePitch.TrySetSampleRate(bytes,rate),"invalid or overflowing rate rejected");
            Check(bytes.AsSpan().SequenceEqual(before),"bad rate is nonmutating");
        }
        var full=Fixture();
        for(var length=0;length<36;length++)Check(!PcmWavePitch.TrySetSampleRate(full.AsSpan(0,length),44100),"truncation rejected");
        if(root is not null)
        {
            foreach(var path in Directory.EnumerateFiles(Path.Combine(root,"sfx"),"*.wav",SearchOption.AllDirectories))
            {
                var bytes=File.ReadAllBytes(path);
                Check(PcmWavePitch.TrySetSampleRate(bytes,22050),"shipped PCM accepts safe pitch: "+Path.GetFileName(path));
            }
        }
        return checks;
    }
}

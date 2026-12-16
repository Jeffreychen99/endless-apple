using System.Buffers.Binary;
using System.IO.Compression;
namespace Endless.Apple.World;
internal static class RasterPng
{
    internal static byte[] Encode(Raster raster)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] {137,80,78,71,13,10,26,10});
        void Chunk(string type, byte[] data)
        {
            var kind = System.Text.Encoding.ASCII.GetBytes(type);
            var length = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(length,data.Length); output.Write(length);
            output.Write(kind); output.Write(data);
            uint crc = 0xffffffff;
            foreach (var value in kind.Concat(data))
            {
                crc ^= value;
                for (var i=0;i<8;i++) crc = (crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0);
            }
            BinaryPrimitives.WriteUInt32BigEndian(length,~crc); output.Write(length);
        }
        var header = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header,raster.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),raster.Height); header[8]=8;header[9]=6;
        Chunk("IHDR",header);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed,CompressionLevel.Fastest,true))
            for (var y=0;y<raster.Height;y++) { z.WriteByte(0); z.Write(raster.Rgba,y*raster.Width*4,raster.Width*4); }
        Chunk("IDAT",compressed.ToArray()); Chunk("IEND",[]);return output.ToArray();
    }
}

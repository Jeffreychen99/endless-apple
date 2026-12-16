using System.Buffers.Binary;
namespace Endless.Apple.World;

/// <summary>Generated original shader resources; their eight-byte header remains owned with the data.</summary>
internal static class DesktopShaderData
{
    internal const int HeaderLength=8;
    internal static byte[]? Load(string? root,string name,ReadOnlySpan<byte> magic,int width,int height,int storageHeight)
    {
        if(root is null)return null;
        var file=Path.Combine(root,"data/meta",name);if(!File.Exists(file))return null;
        var data=File.ReadAllBytes(file);
        if(data.Length!=HeaderLength+width*storageHeight || !data.AsSpan(0,4).SequenceEqual(magic) ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4))!=width ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6))!=height)
            throw new InvalidDataException("Invalid official desktop shader texture: "+name);
        return data;
    }
}

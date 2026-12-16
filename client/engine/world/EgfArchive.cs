using System.Buffers.Binary;
using System.Security.Cryptography;
using System.IO.Compression;

namespace Endless.Apple.World;

/// <summary>Reads bitmap resources directly from an EGF PE file; no Windows runtime.</summary>
public sealed class EgfArchive
{
    private readonly byte[] data;
    private readonly int resourceBase;
    private readonly List<(int Rva, int Size, int Offset)> sections = [];
    private readonly Dictionary<int, Raster> cache = [];
    private readonly Dictionary<int, bool> visible = [];
    private readonly HashSet<int> missing = [];
    internal int MissingBitmapCacheHits {get;private set;}
    private Dictionary<int,int>? graphicAliases;
    public EgfArchive(string path):this(ReadSource(path)){}
    // iPhone bundles retain archive names and original bytes inside gzip; desktop
    // assets stay raw. Inflation happens once per shared archive owner lifetime.
    internal static byte[] ReadSource(string path)
    {
        using var input=File.OpenRead(path);
        if(input.Length<2)throw new InvalidDataException("Truncated EGF file.");
        var first=input.ReadByte();var second=input.ReadByte();input.Position=0;
        if(first!=0x1f || second!=0x8b)
        {
            if(input.Length>128*1024*1024)throw new InvalidDataException("EGF file is too large.");
            var raw=new byte[checked((int)input.Length)];input.ReadExactly(raw);return raw;
        }
        if(input.Length<18)throw new InvalidDataException("Truncated packed EGF file.");
        input.Position=input.Length-4;Span<byte> trailer=stackalloc byte[4];input.ReadExactly(trailer);
        var size=BinaryPrimitives.ReadUInt32LittleEndian(trailer);
        if(size is <64 or >128*1024*1024)throw new InvalidDataException("Invalid packed EGF size.");
        input.Position=0;using var gzip=new GZipStream(input,CompressionMode.Decompress);
        var data=new byte[checked((int)size)];gzip.ReadExactly(data);
        if(gzip.ReadByte()!=-1)throw new InvalidDataException("Packed EGF size mismatch.");
        return data;
    }
    internal EgfArchive(byte[] source)
    {
        data = source;
        if (data.Length < 64 || data[0] != 'M' || data[1] != 'Z') throw new InvalidDataException("Invalid EGF file.");
        var pe = I32(60);
        if (I32(pe) != 0x4550) throw new InvalidDataException("Invalid EGF PE header.");
        var count = U16(pe+6); var optionalSize = U16(pe+20); var optional = pe+24;
        if (U16(optional) != 0x10b || count > 32) throw new InvalidDataException("Unsupported EGF PE layout.");
        for (var i = 0; i < count; i++)
        {
            var p = optional + optionalSize + i*40;
            sections.Add((I32(p+12), I32(p+16), I32(p+20)));
        }
        resourceBase = Offset(I32(optional+112));
    }
    private ReadOnlySpan<byte> Slice(int p, int n)
    {
        if (p < 0 || n < 0 || p > data.Length-n) throw new InvalidDataException("Truncated EGF resource.");
        return data.AsSpan(p,n);
    }
    private int I32(int p) => BinaryPrimitives.ReadInt32LittleEndian(Slice(p,4));
    private int U16(int p) => BinaryPrimitives.ReadUInt16LittleEndian(Slice(p,2));
    private int Offset(int rva)
    {
        foreach (var s in sections) if (rva >= s.Rva && (long)rva < (long)s.Rva+s.Size) return checked(s.Offset+rva-s.Rva);
        throw new InvalidDataException("EGF resource address is outside its sections.");
    }
    private int? FindEntry(int directory, int? id)
    {
        var p = checked(resourceBase+directory); var count = U16(p+12)+U16(p+14);
        for (var i = 0; i < count; i++)
        {
            var key = I32(p+16+i*8);
            if (id == null || key == id) return I32(p+20+i*8);
        }
        return null;
    }
    private int Entry(int directory, int? id) => FindEntry(directory,id)
        ?? throw new InvalidDataException("Required artwork is missing from the graphics archive.");
    public Raster? OptionalBitmap(int graphic)
        =>OptionalBitmapRaw(ResolveGraphic(graphic));
    private Raster? OptionalBitmapRaw(int graphic)
    {
        if (cache.TryGetValue(graphic,out var found)) return found;
        if(missing.Contains(graphic)){MissingBitmapCacheHits++;return null;}
        var type = Entry(0,2);
        if(FindEntry(type & int.MaxValue,checked(graphic+100)) is not null)return BitmapRaw(graphic);
        if(missing.Count<4096)missing.Add(graphic);return null;
    }
    private int ResolveGraphic(int graphic)=>graphicAliases?.GetValueOrDefault(graphic,graphic)??graphic;
    // One-hop aliases preserve raw resource identity; they must not chain when a
    // shifted sequence's destination is also another sequence entry's source.
    internal void AliasGraphic(int source,int destination)
    {graphicAliases??=[];graphicAliases[source]=destination;visible.Remove(source);}
    internal bool MatchesBitmapHash(int graphic,string expected)=>OptionalBitmapRaw(graphic) is not null
        && string.Equals(Convert.ToHexString(SHA256.HashData(BitmapData(graphic))),expected,StringComparison.OrdinalIgnoreCase);
    private readonly Dictionary<int,(int Width,int Height)?> bitmapSizes = new();
    public (int Width,int Height)? BitmapSize(int graphic)
    {
        graphic=ResolveGraphic(graphic);
        if(bitmapSizes.TryGetValue(graphic,out var cached))return cached;
        var type=Entry(0,2);
        (int Width,int Height)? size=null;
        if(FindEntry(type & int.MaxValue,checked(graphic+100)) is not null)
        {
            var dib=BitmapData(graphic);
            if(dib.Length>=40 && BinaryPrimitives.ReadInt32LittleEndian(dib)>=40)
            {
                var width=BinaryPrimitives.ReadInt32LittleEndian(dib[4..]);
                var height=BinaryPrimitives.ReadInt32LittleEndian(dib[8..]);
                if(width is >0 and <=4096 && height is >=-4096 and <=4096 && height!=0)size=(width,Math.Abs(height));
            }
        }
        bitmapSizes[graphic]=size;
        return size;
    }

    public bool HasVisibleBitmap(int graphic)
    {
        if (visible.TryGetValue(graphic,out var found)) return found;
        var bitmap = OptionalBitmap(graphic);
        var value = false;
        if (bitmap is not null)
            for (var i=3; i<bitmap.Rgba.Length; i+=4)
                if (bitmap.Rgba[i]!=0) { value=true; break; }
        visible.Add(graphic,value);
        return value;
    }
    public Raster Bitmap(int graphic)
        =>BitmapRaw(ResolveGraphic(graphic));
    private Raster BitmapRaw(int graphic)
    {
        if (cache.TryGetValue(graphic,out var found)) return found;
        var raster = Raster.FromDib(BitmapData(graphic));
        cache.Add(graphic,raster); return raster;
    }
    private ReadOnlySpan<byte> BitmapData(int graphic)
    {
        var type = Entry(0,2);
        var name = Entry(type & int.MaxValue,checked(graphic+100));
        var language = Entry(name & int.MaxValue,null);
        if (type >= 0 || name >= 0 || language < 0) throw new InvalidDataException("Unexpected bitmap resource tree.");
        var entry = checked(resourceBase+language);
        return Slice(Offset(I32(entry)),I32(entry+4));
    }
}

public sealed record Raster(int Width, int Height, byte[] Rgba)
{
    public static Raster FromDib(ReadOnlySpan<byte> dib)
    {
        if (dib.Length < 40) throw new InvalidDataException("Truncated bitmap.");
        var header = BinaryPrimitives.ReadInt32LittleEndian(dib);
        var width = BinaryPrimitives.ReadInt32LittleEndian(dib[4..]);
        var signedHeight = BinaryPrimitives.ReadInt32LittleEndian(dib[8..]);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
        var compression = BinaryPrimitives.ReadInt32LittleEndian(dib[16..]);
        if (header < 40 || width <= 0 || width > 4096 || signedHeight == 0 || signedHeight is < -4096 or > 4096
            || (compression != 0 && !(compression == 3 && bits == 16)) || bits is not (8 or 16 or 24 or 32)) throw new InvalidDataException("Unsupported bitmap format.");
        var height = Math.Abs(signedHeight);
        var colors = bits == 8 ? BinaryPrimitives.ReadInt32LittleEndian(dib[32..]) : 0;
        if (bits == 8 && colors == 0) colors = 256;
        if (colors < 0 || colors > 256) throw new InvalidDataException("Invalid palette.");
        uint red = 0x7c00, green = 0x03e0, blue = 0x001f;
        var masksSize = compression == 3 && header == 40 ? 12 : 0;
        if (compression == 3)
        {
            if (dib.Length < 52) throw new InvalidDataException("Truncated bitmap masks.");
            red = BinaryPrimitives.ReadUInt32LittleEndian(dib[40..]);
            green = BinaryPrimitives.ReadUInt32LittleEndian(dib[44..]);
            blue = BinaryPrimitives.ReadUInt32LittleEndian(dib[48..]);
            if (!((red == 0xf800 && green == 0x07e0) || (red == 0x7c00 && green == 0x03e0)) || blue != 0x001f)
                throw new InvalidDataException("Unsupported bitmap color masks.");
        }
        var offset = checked(header+colors*4+masksSize); var stride = checked((width*bits+31)/32*4);
        if ((long)offset+(long)stride*height > dib.Length) throw new InvalidDataException("Truncated bitmap pixels.");
        var pixels = new byte[checked(width*height*4)];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        {
            var p = offset + (signedHeight > 0 ? height-1-y : y)*stride+x*(bits/8);
            if (bits == 8)
            {
                var index = dib[p]; if (index >= colors) throw new InvalidDataException("Invalid palette index.");
                p = header+index*4;
            }
            var q = (y*width+x)*4;
            if (bits == 16)
            {
                var value = BinaryPrimitives.ReadUInt16LittleEndian(dib[p..]);
                byte Channel(uint mask)
                {
                    var shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
                    return (byte)(((value & mask) >> shift)*255/(mask >> shift));
                }
                pixels[q] = Channel(red); pixels[q+1] = Channel(green); pixels[q+2] = Channel(blue);
                pixels[q+3] = (byte)(value == 0 ? 0 : 255);
                continue;
            }
            pixels[q] = dib[p+2]; pixels[q+1] = dib[p+1]; pixels[q+2] = dib[p];
            pixels[q+3] = (byte)((dib[p] | dib[p+1] | dib[p+2]) == 0 ? 0 : 255);
        }
        return new(width,height,pixels);
    }
}

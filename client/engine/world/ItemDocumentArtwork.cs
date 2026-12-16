namespace Endless.Apple.World;

/// <summary>Original illustrated inventory documents: current gfx030 resource100+effect target.</summary>
public sealed class ItemDocumentArtwork(string root)
{
    private EgfArchive? archive;
    private readonly HashSet<int> opaquePages=[];
    public Raster? Find(int graphic)
    {
        if(graphic is <=0 or >64008)return null;
        archive??=new(Path.Combine(root,"gfx","gfx030.egf"));
        if(archive.OptionalBitmap(graphic) is not {} source)return null;
        // This archive belongs only to the reader: prepare its cached page once.
        // World sprite black-keying would otherwise erase black lettering.
        if(opaquePages.Add(graphic))for(var i=3;i<source.Rgba.Length;i+=4)source.Rgba[i]=255;
        return source;
    }
}

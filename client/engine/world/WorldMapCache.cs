using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public static class WorldMapCache
{
    // Map metadata uses three EO bytes. The wire transfer limit is separate
    // from an already available, validated local map's supported file size.
    public const int MaximumFileSize=16194276;
    // The map version byte is identical across the inline and reference
    // layouts. The release's resource publication identifies the asset set.
    public static bool UsesResourceReferences(string assetRoot) =>
        File.Exists(Path.Combine(assetRoot,"data","pub","dat_res001.epf"));
    public static WorldMap LoadBundled(string assetRoot,int mapId)
    {
        if(mapId is <=0 or >64008)throw new InvalidDataException("Invalid map identifier.");
        var bytes=File.ReadAllBytes(Path.Combine(assetRoot,"data","maps",$"{mapId:D5}.emf"));
        var catalog=ResourceCatalog.Load(assetRoot);
        return WorldMap.Load(bytes,catalog!=null,catalog);
    }

    public static WorldMap Load(string assetRoot, int mapId, int revisionLow, int revisionHigh, int fileSize)
    {
        if (mapId is <= 0 or > 64008) throw new InvalidDataException("Invalid map identifier.");
        return Validate(File.ReadAllBytes(Path.Combine(assetRoot,"data","maps",$"{mapId:D5}.emf")),
            revisionLow,revisionHigh,fileSize,UsesResourceReferences(assetRoot),assetRoot);
    }

    public static async Task<WorldMap> LoadOrDownloadAsync(string assetRoot,string cacheRoot,int mapId,
        int revisionLow,int revisionHigh,int fileSize,Func<CancellationToken,Task<byte[]>> download,CancellationToken token)
    {
        if(mapId is <=0 or >64008 || fileSize is <135 or >MaximumFileSize)
            throw new InvalidDataException("Unsupported map metadata.");
        var name=$"{mapId:D5}.emf";
        var usesResourceReferences=UsesResourceReferences(assetRoot);
        foreach(var path in new[]{Path.Combine(cacheRoot,name),Path.Combine(assetRoot,"data","maps",name)})
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await Task.Run(async()=>
                {
                    if(new FileInfo(path).Length!=fileSize)throw new InvalidDataException("Cached map size differs from the server.");
                    var local=await File.ReadAllBytesAsync(path,token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return Validate(local,revisionLow,revisionHigh,fileSize,usesResourceReferences,assetRoot);
                },token);
            }
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
            catch(InvalidDataException){}
        }
        if(fileSize>RechargedMapDownload.MaximumFileSize)
            throw new InvalidDataException("This map is not available locally and exceeds the supported download size.");
        var bytes=await download(token);
        var map=await Task.Run(()=>Validate(bytes,revisionLow,revisionHigh,fileSize,usesResourceReferences,assetRoot),token);
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(cacheRoot);
        var temporary=Path.Combine(cacheRoot,$".{name}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary,bytes,token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary,Path.Combine(cacheRoot,name),overwrite:true);
        }
        finally {if(File.Exists(temporary))File.Delete(temporary);}
        return map;
    }

    public static WorldMap Validate(byte[] bytes, int revisionLow, int revisionHigh, int fileSize,bool usesResourceReferences=false,string? assetRoot=null)
    {
        if (bytes.Length < 7 || bytes.Length != fileSize
            || EoWire.Number(bytes.AsSpan(3,2)) != revisionLow
            || EoWire.Number(bytes.AsSpan(5,2)) != revisionHigh)
            throw new InvalidDataException("Cached map differs from the server. A map download is required.");
        return WorldMap.Load(bytes,usesResourceReferences,usesResourceReferences && assetRoot!=null?ResourceCatalog.Load(assetRoot):null);
    }
}

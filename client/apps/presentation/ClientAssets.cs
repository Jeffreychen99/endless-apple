using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Main-thread decoded UI assets; native images still belong to individual views.</summary>
internal sealed class ClientAssets
{
    private static readonly Dictionary<string,ClientAssets> roots=new(StringComparer.Ordinal);
    private readonly Dictionary<string,EgfArchive> archives=new(StringComparer.Ordinal);
    public WorldAssetStore Store {get;}
    private readonly Lazy<WorldMapDirectory?> mapDirectory;
    internal string? MapName(int id)=>mapDirectory.Value?.Name(id);
#if MACCATALYST
    internal Lazy<DesktopChatFilter?> ChatFilter {get;}
#endif
    private ClientAssets(string root)
    {
        Store=new(root);
#if MACCATALYST
        ChatFilter=new(()=>
        {
            try{return DesktopChatFilter.Load(root);}
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return null;}
        });
#endif
        mapDirectory=new(()=>
        {
            try{return WorldMapDirectory.Load(root);}
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return null;}
        });
    }
    public static ClientAssets For(string root)
    {
        lock(roots)
        {
        var path=Path.GetFullPath(root);
        if(!roots.TryGetValue(path,out var value))
        {
            // Runtime has one immutable bundle root; bound diagnostic-root retention.
            if(roots.Count==4)roots.Clear();
            roots.Add(path,value=new(path));
        }
        return value;
        }
    }
    public EgfArchive Archive(string relativePath)
    {
        if(!archives.TryGetValue(relativePath,out var archive))archives.Add(relativePath,archive=Store.CreateArchive(relativePath));
        return archive;
    }
    public static void Release(string root)
    {lock(roots)roots.Remove(Path.GetFullPath(root));}
}

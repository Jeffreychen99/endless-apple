namespace Endless.Apple.World;

/// <summary>Immutable asset files/catalogs shared by explicit UI and rendering owners.</summary>
public sealed class WorldAssetStore
{
    private readonly string root;
    private readonly Dictionary<string,WeakReference<byte[]>> files=new(StringComparer.Ordinal);
    private readonly Lazy<ItemCatalog> items;
    private readonly Lazy<NpcCatalog> npcs;
    private readonly Lazy<ClassCatalog> classes;
    private readonly Lazy<QuestCatalog> quests;
    private readonly Lazy<SkillCatalog> skills;
    private readonly Lazy<NpcPlacementCatalog> npcPlacements;
    public WorldAssetStore(string root)
    {
        this.root=Path.GetFullPath(root);
        items=new(()=>ItemCatalog.Load(this.root).Freeze());npcs=new(()=>NpcCatalog.Load(this.root).Freeze());
        classes=new(()=>ClassCatalog.Load(this.root).Freeze());quests=new(()=>QuestCatalog.Load(this.root).Freeze());
        skills=new(()=>SkillCatalog.Load(this.root).Freeze());
        npcPlacements=new(()=>NpcPlacementCatalog.Load(this.root));
    }
    public ItemCatalog Items=>items.Value;
    public NpcCatalog Npcs=>npcs.Value;
    public ClassCatalog Classes=>classes.Value;
    public QuestCatalog Quests=>quests.Value;
    public SkillCatalog Skills=>skills.Value;
    public NpcPlacementCatalog NpcPlacements=>npcPlacements.Value;
    public long LoadedArchiveBytes
    {get{lock(files){long bytes=0;foreach(var file in files.Values)if(file.TryGetTarget(out var data))bytes+=data.Length;return bytes;}}}
    // Decoded caches and resource aliases remain owner-local and never cross workers.
    public EgfArchive CreateArchive(string relativePath)
    {
        var path=Path.GetFullPath(Path.Combine(root,relativePath));
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.Ordinal))throw new ArgumentException("Archive must be under the asset root.",nameof(relativePath));
        lock(files)
        {
            // Share while an archive owner is alive, without retaining hundreds
            // of MB of source files after a world/view owner has been released.
            if(!files.TryGetValue(path,out var weak) || !weak.TryGetTarget(out var data))
            {data=EgfArchive.ReadSource(path);files[path]=new(data);}
            return new(data);
        }
    }
}

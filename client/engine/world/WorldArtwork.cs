using Endless.Apple.Protocol;
using System.Runtime.CompilerServices;

namespace Endless.Apple.World;

/// <summary>Session-owned artwork cache. Use from one rendering worker at a time.</summary>
public sealed class WorldArtwork(string root,WorldNpcIdleAnimation? npcIdle=null,WorldAssetStore? assets=null)
{
    public WorldNpcIdleAnimation NpcIdle {get;}=npcIdle??new();
    internal TerrainFrameCache TerrainCache {get;}=new();
    internal TerrainChunkCache TerrainChunks {get;}=new();
    internal SceneCompositor.SceneScratch Scratch {get;}=new();
    internal bool TerrainCacheEnabled {get;set;}=true;
    private WorldRenderPlan? terrainAnimationPlan;
    private int terrainAnimationFill;
    private bool slowTerrain,fastTerrain;
    private void ObserveDesktopTerrain(WorldMap map)
    {
        var plan=WorldRenderPlan.For(map);
        if(ReferenceEquals(terrainAnimationPlan,plan) && terrainAnimationFill==map.FillTile)return;
        terrainAnimationPlan=plan;terrainAnimationFill=map.FillTile;
        slowTerrain=false;fastTerrain=false;
        var terrain=Archive(4);
        foreach(var graphic in plan.Terrain.Values.Append(map.FillTile).Where(id=>id>0).Distinct())
        {
            var width=terrain.BitmapSize(graphic)?.Width;
            slowTerrain|=width==256;fastTerrain|=width==257;
            if(slowTerrain && fastTerrain)break;
        }
    }
    internal int DesktopTerrainPhase(WorldMap map,long now)
    {
        ObserveDesktopTerrain(map);
        var tick=(int)((ulong)(now/100)%20);
        // Keep the cache key stable on static maps and encode the fast frame
        // separately for maps that mix 256 and 257 pixel sheets.
        return (slowTerrain?tick/5:0) | (fastTerrain?((tick%4)+1)<<2:0);
    }

    private sealed record AnimationProfile(int FillTile,int Interval);
    private readonly ConditionalWeakTable<PreparedScenery[],AnimationProfile> animationProfiles=new();
    internal int AnimationInterval(WorldMap map)
    {
        var scenery=Scenery(map);
        if(animationProfiles.TryGetValue(scenery,out var profile) && profile.FillTile==map.FillTile)return EnvironmentInterval(map,profile.Interval);
        var variableWall=scenery.Any(e=>e.Layer is 2 or 4 or 7 or 8 or 9 or 13 && e.WallStyle%6 is >=2 and <=5);
        var animated=scenery.Any(e=>e.Switch is null && e.Mechanism is null && e.Frames>1 && !e.DoorFrames && !(e.WallVariant==16 && e.Frames==2)
            || e.Resource is {} r && r.Active.Frames>1);
        var interval=variableWall?50:animated?(DesktopEnvironmentEffects?500:250):int.MaxValue;
        if(DesktopEnvironmentEffects && interval>100 && scenery.Any(e=>e.FastDesktopAnimation))interval=100;
        if(DesktopEnvironmentEffects)
        {
            ObserveDesktopTerrain(map);
            interval=Math.Min(interval,fastTerrain?100:slowTerrain?500:int.MaxValue);
        }
        else if(!animated && !variableWall)
            foreach(var graphic in WorldRenderPlan.For(map).Terrain.Values.Append(map.FillTile).Where(id=>id>0).Distinct())
                if(Archive(4).BitmapSize(graphic)?.Width==256){interval=250;break;}
        // FillTile is independent of the layer definitions used by Scenery.
        // Keep only the latest fill profile per weakly retained geometry array.
        animationProfiles.Remove(scenery);
        animationProfiles.Add(scenery,new(map.FillTile,interval));return EnvironmentInterval(map,interval);
    }
    private int EnvironmentInterval(WorldMap map,int interval)=>DesktopEnvironmentEffects &&
        (map.AuthoredWeather.Kind==DesktopWaterLight.WeatherKind || DesktopLightFlicker.UsesClock(map) ||
            map.LightMode==3 || LightClock.Animating || MapEffects.HasEffects(map))
        ?Math.Min(interval,100):interval;
    private DesktopWaterLight? waterLight;
    private bool checkedWaterLight;
    internal DesktopWaterLight? WaterLight
    {
        get
        {
            if(!checkedWaterLight){waterLight=DesktopWaterLight.Load(root);checkedWaterLight=true;}
            return waterLight;
        }
    }
    private readonly Dictionary<int,EgfArchive> archives = new();
    private readonly ConditionalWeakTable<WorldMap,PreparedScenery[]> scenery=new();
    private ConditionalWeakTable<WorldMap,PreparedScenery[]>? desktopScenery;
    private bool latestSceneryDesktop;
    private WorldMap? latestSceneryMap;
    private PreparedScenery[]? latestScenery;
    internal PreparedScenery[] Scenery(WorldMap map)
    {
        // Only one current map is retained strongly. State-only snapshots share
        // geometry; returning to an older map can still use its weak cache entry.
        if(latestSceneryDesktop==DesktopEnvironmentEffects && latestSceneryMap is {} previous && PreparedScenery.SharesDefinitions(previous,map))
        {latestSceneryMap=map;return latestScenery!;}
        var cache=DesktopEnvironmentEffects?(desktopScenery??=new()):scenery;
        if(!cache.TryGetValue(map,out var prepared))
        {prepared=PreparedScenery.Create(map,this);cache.Add(map,prepared);}
        latestSceneryDesktop=DesktopEnvironmentEffects;latestSceneryMap=map;latestScenery=prepared;return prepared;
    }
    internal bool SceneryIndexEnabled {get;set;}=true;
    private readonly ConditionalWeakTable<PreparedScenery[],SceneryViewportIndex> sceneryIndexes=new();
    internal void VisibleScenery(PreparedScenery[] entries,WorldCamera camera,double scale,List<PreparedScenery> output)
    {
        if(!sceneryIndexes.TryGetValue(entries,out var index))
        {index=new(entries);sceneryIndexes.Add(entries,index);}
        index.Select(entries,camera,scale,output);
    }
    internal DesktopCastClock CastClock {get;}=new();
    internal DesktopFishingClock FishingClock {get;}=new();
    public bool DesktopEnvironmentEffects {get;set;}
    internal DesktopSceneryBlendClock SceneryBlendClock {get;}=new();
    internal DesktopLightClock LightClock {get;}=new();
    internal DesktopLightFlicker LightFlicker {get;}=new();
    private DesktopMapEffects? mapEffects;
    internal DesktopMapEffects MapEffects=>mapEffects??=new(root,()=>Archive(3).OptionalBitmap(13));
    public bool DesktopLifeEffects {get;set;}
    private bool lifeMarkersLoaded;
    private Raster? lifeMarkers;
    internal Raster? LifeMarkers
    {
        get
        {
            if(lifeMarkersLoaded)return lifeMarkers;
            lifeMarkersLoaded=true;
            try
            {
                if(Archive(3).OptionalBitmap(45) is {Width:216,Height:316} sheet)lifeMarkers=sheet;
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){}
            return lifeMarkers;
        }
    }
    private int desktopPulseFrame;
    private long? desktopViewportTick;
    // Official default viewport gate:20ticks of the5ms multimedia timer.
    internal void AdvanceDesktopViewport(long now)
    {
        var tick=now/100;
        if(desktopViewportTick==tick)return;
        desktopViewportTick=tick;
        if(DesktopEnvironmentEffects){SceneryBlendClock.Advance();MapEffects.Advance();}
        if(DesktopLifeEffects)desktopPulseFrame=(desktopPulseFrame+1)%CharacterLifePresentation.DesktopCycleFrames;
    }
    internal int DownedBodyOpacity=>CharacterLifePresentation.DesktopOpacity(desktopPulseFrame);
    internal int SceneEntityCapacity {get;set;}
    internal bool SceneCullingEnabled {get;set;}=true;
    private readonly Dictionary<int,(int Width,int Height)> npcBounds=[];
    internal (int Width,int Height) NpcBounds(int graphic)
    {
        if(npcBounds.TryGetValue(graphic,out var size))return size;
        // Every pose, including sleep and special frames, may be oversized.
        for(var frame=0;frame<40;frame++)
            if(Archive(24).BitmapSize((graphic-1)*40+1+frame) is {} bounds)
                size=(Math.Max(size.Width,bounds.Width),Math.Max(size.Height,bounds.Height));
        npcBounds[graphic]=size;return size;
    }
    private readonly Dictionary<int,WallArtwork> objects=[];
    private readonly Dictionary<int,WallArtwork> overlays=[];
    private readonly Dictionary<int,WallArtwork> walls=[];
    internal WallArtwork ObjectSheet(int graphic,Raster source)=>Sheet(objects,graphic,source,true);
    internal WallArtwork OverlaySheet(int graphic,Raster source)=>Sheet(overlays,graphic,source,true);
    internal WallArtwork Wall(int graphic,Raster source)=>Sheet(walls,graphic,source,false);
    private static WallArtwork Sheet(Dictionary<int,WallArtwork> cache,int graphic,Raster source,bool objectSheet)
    {
        if(!cache.TryGetValue(graphic,out var sheet)){sheet=WallArtwork.Read(source,objectSheet);cache.Add(graphic,sheet);}
        return sheet;
    }
    private NpcPlacementCatalog? npcPlacements;
    internal NpcPlacementCatalog NpcPlacements=>npcPlacements??=assets?.NpcPlacements??NpcPlacementCatalog.Load(root);
    private SkillCatalog? skills;
    internal SkillCatalog Skills=>skills??=assets?.Skills??SkillCatalog.Load(root);
    private MountCatalog? mounts;
    internal MountPlacement? Mount(int graphic)=>(mounts??=MountCatalog.Load(root)).Find(graphic);
    private ItemCatalog? items;
    private CharacterPoseCache? poses;
    internal CharacterPoseCache Poses=>poses??=new(Items,HasLayerArtwork);
    private bool HasLayerArtwork(CharacterLayer layer)=>Archive(layer.Archive).HasVisibleBitmap(layer.Graphic);
    private EffectCatalog? effects;
    public EffectCatalog Effects
    {
        get
        {
            if(effects is null)
                try{effects=EffectCatalog.Load(root);}
                catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException){effects=EffectCatalog.Empty;}
            return effects;
        }
    }
    private NpcCatalog? npcs;
    private Raster? combatSprites;
    private bool combatSpritesLoaded;
    private NpcStatusArtwork? npcStatus;
    public NpcStatusArtwork NpcStatus
    {
        get
        {
            if(npcStatus is null)
                try{npcStatus=new(Archive(3).OptionalBitmap(2));}
                catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException){npcStatus=new(null);}
            return npcStatus;
        }
    }
    private Raster? emotes;
    private bool emotesLoaded;
    public Raster? EmoteSheet
    {
        get
        {
            if(!emotesLoaded)
            {
                emotes=Archive(3).OptionalBitmap(7);
                if(emotes is not {Width:200,Height:950})emotes=null;
                emotesLoaded=true;
            }
            return emotes;
        }
    }
    private SpeechOverlay? speech;
    public SpeechOverlay Speech=>speech??=new();
    public Raster? CombatSprites
    {
        get
        {
            if(!combatSpritesLoaded)
            {
                var path=Path.Combine(root,"classic","gfx002.egf");
                if(File.Exists(path))combatSprites=new EgfArchive(path).OptionalBitmap(58);
                combatSpritesLoaded=true;
            }
            return combatSprites;
        }
    }
    public NpcCatalog Npcs => npcs ??= assets?.Npcs??NpcCatalog.Load(root);
    public ItemCatalog Items => items ??= assets?.Items??ItemCatalog.Load(root);
    public EgfArchive Archive(int id)
    {
        if (!archives.TryGetValue(id,out var archive))
        {
            archive = assets?.CreateArchive($"gfx/gfx{id:D3}.egf")??new EgfArchive(Path.Combine(root,"gfx",$"gfx{id:D3}.egf"));
            // The current female Lasergun pack has a blank12501, then the
            // ten standing/walk frames at12502..12511. Match exact original
            // resource fingerprints so fixed or different packs stay untouched.
            if(id==21 && !archive.HasVisibleBitmap(12501)
                && archive.MatchesBitmapHash(12502,"e5c94dfd57739954e9ad2001f306399dfb08642b5a90cc731e4c9063da859eb5")
                && archive.MatchesBitmapHash(12511,"923381fde30b11660383423afa184ae2a2142f8da8154dde1b5eb381302583e3"))
                for(var graphic=12501;graphic<=12510;graphic++)archive.AliasGraphic(graphic,graphic+1);
            archives[id]=archive;
        }
        return archive;
    }
}

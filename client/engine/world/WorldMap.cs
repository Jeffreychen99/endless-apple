using Endless.Apple.Protocol;
using System.Text;

namespace Endless.Apple.World;

public sealed record MapResource(int Id,int X,int Y,int Type)
{
    // Official gathering tools: pickaxe 14 handles minerals 3/4; axe 15 handles wood 5/6.
    public bool MatchesTool(ItemAppearance? tool)=>tool is {Type:10} && (tool.Subtype switch
    {
        14=>Type is 3 or 4,
        15=>Type is 5 or 6,
        _=>false
    });
    public int PublicationId {get;init;}
    public int Capacity {get;init;}
    public int ItemId {get;init;}
    public int ActiveShadowGraphic {get;init;}
    public int ActiveOverlayGraphic {get;init;}
    public int ActiveObjectGraphic {get;init;}
}
public sealed record MapAreaBanner(int X,int Y,int Radius,int MinLevel,int MaxLevel,int Graphic)
{
    public bool Contains(int x,int y,int? level)=>Math.Abs(x-X)+Math.Abs(y-Y)<=Radius &&
        (MinLevel==0 || level>=MinLevel) && (MaxLevel==0 || level<=MaxLevel);
}
public readonly record struct MapSwitchTile(int Id,bool VisibleWhenOff);
public sealed record MapSign(int X,int Y,int Kind,int QuestId,int Picture,int Condition,string Title,string Message);
public sealed record MapChest(int X,int Y,int Type,int Key);
public sealed record MapNpcPlacement(int X,int Y,int DefinitionId,int InstanceKey);
public sealed record MapTile(int X, int Y, int Graphic, int Height = 0);
public sealed record MapPortal(int X, int Y, int Type, int Key = 0, int MinimumLevel = 0, int DestinationMapId = 0)
{
    public bool SharedKeyDoor {get;init;}
    public int Flags {get;init;}
    public bool ShowsControlledGateNotice=>Type==6 && (Flags&8)!=0;
    public bool StartsOpen => WorldTileRules.PortalStartsOpen(Type);
    public bool IsOrdinaryDoor => Type == 3 && Key == 0 && MinimumLevel == 0;
}
public sealed record WorldMap(string Name, int Width, int Height, int FillTile, IReadOnlyList<MapTile>[] Layers)
{
    // Ground images depend only on these immutable definitions, not lighting,
    // switches, resources or other state applied after terrain composition.
    internal bool SharesTerrain(WorldMap other)=>ReferenceEquals(Layers[0],other.Layers[0])
        && Width==other.Width && Height==other.Height && FillTile==other.FillTile;
    internal bool SharesPressureRules(WorldMap other)=>DefaultFootprintKind==other.DefaultFootprintKind &&
        ReferenceEquals(FootprintGraphics,other.FootprintGraphics);
    internal int TerrainIdentityHash()=>HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Layers[0]),Width,Height,FillTile);

    /// <summary>Apply one authoritative environment snapshot without rebuilding map definitions.</summary>
    public WorldMap WithEnvironment(ReadOnlyMemory<byte> switchValues,
        IReadOnlyDictionary<int,MapMechanismState> mechanismStates,int lightPhase,
        ServerMapLight? serverLight,int ambientVariant,IReadOnlySet<int>? enabledAmbientGroups=null,bool trapPulse=false,bool trapPhaseReceived=false,IReadOnlySet<(int,int)>? heldTraps=null)
    {
        var groups=enabledAmbientGroups??EnabledAmbientGroups;
        var held=heldTraps??HeldTrapTiles;
        if(ReferenceEquals(groups,EnabledAmbientGroups) && SwitchValues.Equals(switchValues) && ReferenceEquals(MechanismStates,mechanismStates) &&
           LightPhase==lightPhase && ServerLight==serverLight && AmbientVariant==ambientVariant && TrapPulse==trapPulse && TrapPhaseReceived==trapPhaseReceived && ReferenceEquals(held,HeldTrapTiles))return this;
        return this with {SwitchValues=switchValues,MechanismStates=mechanismStates,
            LightPhase=lightPhase,ServerLight=serverLight,AmbientVariant=ambientVariant,EnabledAmbientGroups=groups,TrapPulse=trapPulse,TrapPhaseReceived=trapPhaseReceived,HeldTrapTiles=held};
    }

    public MapSpawnPoint? SpawnPoint {get;init;}
    public IReadOnlyList<MapNpcPlacement> NpcPlacements {get;init;}=Array.Empty<MapNpcPlacement>();
    public int? SceneNpcInstanceId(int definition)=>NpcPlacements.FirstOrDefault(n=>n.DefinitionId==definition) is {InstanceKey:>0} placed?60000+placed.InstanceKey:null;
    public int MusicId {get;init;}
    public MapLoopSounds AmbientLoops {get;init;}
    public int LightMode {get;init;}
    public ServerMapLight? ServerLight {get;init;}
    public int LightPhase {get;init;}
    public int AmbientVariant {get;init;}
    public IReadOnlySet<(int,int)> HeldTrapTiles {get;init;}=System.Collections.Frozen.FrozenSet<(int,int)>.Empty;
    public bool TrapPhaseReceived {get;init;}
    public bool TrapPulse {get;init;}
    public IReadOnlySet<int> EnabledAmbientGroups {get;init;}=System.Collections.Frozen.FrozenSet<int>.Empty;
    public IReadOnlyDictionary<int,MapMechanismState> MechanismStates {get;init;}=new Dictionary<int,MapMechanismState>();
    public MapWeather AuthoredWeather {get;init;}
    public int BrightLight {get;init;}
    public int AmbientLight {get;init;}
    public int EntityLightPercent {get;init;}=100;
    public int MusicControl {get;init;}
    public bool BlocksFastTravel {get;init;}
    public bool BlocksGroundDrops {get;init;}
    public bool MutesPlayerSteps {get;init;}
    public int TerrainMovementMode {get;init;}
    public int DefaultFootprintKind {get;init;}
    public IReadOnlyList<(int Graphic,int Kind)> FootprintGraphics {get;init;}=[];
    public bool HasPressureTerrain=>DefaultFootprintKind==3 || DefaultFootprintKind==0 && FootprintGraphics.Any(entry=>entry.Kind==3);
    public int FootprintKindAt(int x,int y)=>DefaultFootprintKind!=0?DefaultFootprintKind:
        FootprintGraphics.Count==0?0:FootprintKindForGraphic(GroundGraphicAt(x,y));
    public int FootprintKindForGraphic(int graphic)
    {
        if(DefaultFootprintKind>0)return DefaultFootprintKind;
        var kind=0;
        foreach(var entry in FootprintGraphics)if(entry.Graphic==graphic)kind=entry.Kind;
        return kind;
    }
    public bool AllowsAnyChairSide {get;init;}
    public bool AllowsPlayerGhostWalk {get;init;}
    public bool RestrictsInvitationsInGhostMode {get;init;}
    public bool PlayerCombatAllowed {get;init;}
    public IReadOnlySet<(int X,int Y)> RestrictedTiles { get; init; } = new HashSet<(int,int)>();
    public ReadOnlyMemory<byte> SwitchValues {get;init;}
    public IReadOnlyDictionary<(int X,int Y),MapSwitchTile> SwitchTiles {get;init;}=new Dictionary<(int,int),MapSwitchTile>();
    public IReadOnlyList<MapTrap> Traps {get;init;}=[];
    public IReadOnlyList<MapMechanism> Mechanisms {get;init;}=[];
    public IReadOnlyList<MapAmbientEffect> AmbientEffects {get;init;}=[];
    public IReadOnlyList<MapAreaBanner> AreaBanners {get;init;}=[];
    public IReadOnlyList<MapSign> Signs {get;init;}=[];
    public IReadOnlyList<MapChest> Chests {get;init;} = [];
    public IReadOnlyList<MapResource> Resources {get;init;} = [];
    public IReadOnlyList<MapPortal> Portals { get; init; } = [];
    public IReadOnlyDictionary<(int X,int Y),int> TileTypes {get;init;} = new Dictionary<(int,int),int>();
    // Environment copies retain the same immutable definitions. Key indexes by
    // their actual definitions so light/switch updates do not rebuild lookup data.
    private static class TileIndex<T> where T:class
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<T>,Dictionary<(int,int),T>> indexes=new();
        internal static T? At(IReadOnlyList<T> tiles,int x,int y,
            System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<T>,Dictionary<(int,int),T>>.CreateValueCallback create)
            =>tiles.Count==0?null:indexes.GetValue(tiles,create).GetValueOrDefault((x,y));
        internal static Dictionary<(int,int),T> Build(IReadOnlyList<T> tiles,Func<T,(int,int)> key)
        {
            var result=new Dictionary<(int,int),T>(tiles.Count);
            foreach(var tile in tiles)result.TryAdd(key(tile),tile);
            return result;
        }
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<MapResource>,ResourceIndex> resourceIndexes=new();
    private sealed class ResourceIndex
    {
        internal readonly Dictionary<(int,int),MapResource> Tiles;
        internal readonly Dictionary<int,MapResource> Ids;
        internal ResourceIndex(IReadOnlyList<MapResource> resources)
        {
            Tiles=new(resources.Count);Ids=new(resources.Count);
            foreach(var resource in resources){Tiles.TryAdd((resource.X,resource.Y),resource);Ids.TryAdd(resource.Id,resource);}
        }
    }
    private ResourceIndex IndexedResources=>resourceIndexes.GetValue(Resources,static resources=>new(resources));
    /// <summary>Server-authorized raw14/78: clear collision and object/wall graphics in this scene only.</summary>
    public WorldMap ClearSceneTile(int x,int y)
    {
        if(x<0 || y<0 || x>=Width || y>=Height)return this;
        if(!RestrictedTiles.Contains((x,y)) && !TileTypes.ContainsKey((x,y))
            && !new[]{4,8,9}.Any(layer=>Layers[layer].Any(t=>t.X==x && t.Y==y)))return this;
        var restricted=new HashSet<(int,int)>(RestrictedTiles);restricted.Remove((x,y));
        var types=new Dictionary<(int,int),int>(TileTypes);types.Remove((x,y));
        var layers=(IReadOnlyList<MapTile>[])Layers.Clone();
        // Official map graphics arrays:15f744=object4,103e6c=wall8,1226b4=wall9.
        foreach(var layer in new[]{4,8,9})layers[layer]=Layers[layer].Where(t=>t.X!=x || t.Y!=y).ToArray();
        return this with {RestrictedTiles=restricted,TileTypes=types,Layers=layers};
    }
    public int GroundGraphicAt(int x,int y)=>Layers.Length==0?FillTile:
        TileIndex<MapTile>.At(Layers[0],x,y,static list=>TileIndex<MapTile>.Build(list,static tile=>(tile.X,tile.Y)))?.Graphic??FillTile;
    public MapPortal? PortalAt(int x,int y)=>TileIndex<MapPortal>.At(Portals,x,y,static list=>TileIndex<MapPortal>.Build(list,static tile=>(tile.X,tile.Y)));
    public MapSign? SignAt(int x,int y)=>TileIndex<MapSign>.At(Signs,x,y,static list=>TileIndex<MapSign>.Build(list,static tile=>(tile.X,tile.Y)));
    public MapChest? ChestAt(int x,int y)=>TileIndex<MapChest>.At(Chests,x,y,static list=>TileIndex<MapChest>.Build(list,static tile=>(tile.X,tile.Y)));
    public MapResource? ResourceAt(int x,int y)=>Resources.Count==0?null:IndexedResources.Tiles.GetValueOrDefault((x,y));
    public MapResource? ResourceById(int id)=>Resources.Count==0?null:IndexedResources.Ids.GetValueOrDefault(id);
    public bool IsChair(int x,int y)=>ResourceAt(x,y) is null && WorldChairRules.IsChair(TileTypes.GetValueOrDefault((x,y)));
    public bool CanSitOnChair(int fromX,int fromY,int x,int y)
        =>IsChair(x,y) && (AllowsAnyChairSide && Math.Abs(fromX-x)+Math.Abs(fromY-y)==1
            || WorldChairRules.CanSit(TileTypes.GetValueOrDefault((x,y)),fromX,fromY,x,y));
    // Windows46dc94 only picks kind60 when the player stands on its tile.
    // The subsequent 4f6fb0 interaction check accepts the same tile or one cardinal step.
    public bool CanClickDesktopQuestObject(int x,int y,int playerX,int playerY)
    {
        var distance=Math.Abs(x-playerX)+Math.Abs(y-playerY);
        return TileTypes.GetValueOrDefault((x,y)) switch {60=>distance==0,61 or 62=>distance<=1,_=>false};
    }
    public bool IsObjectTile(int x,int y)=>SignAt(x,y) is {Kind:0} || IsChair(x,y) || TileTypes.GetValueOrDefault((x,y))==67 && ChestAt(x,y) is not null || ResourceAt(x,y) is not null || TileTypes.GetValueOrDefault((x,y)) is 60 or 61 or 62 or 64 or >=70 and <=77 or 80 or 82 or 88;
    public int? GatheringTarget(WorldActor actor,ItemCatalog catalog)
    {
        // Current official 0x4e43c9..0x4e447d: pickaxe 14 → minerals 3/4; axe 15 → wood 5/6.
        if(actor.Equipment.Count<4 || catalog.Find(actor.Equipment[3]) is not {Type:10,Subtype:14 or 15} tool)return null;
        var x=actor.X+(actor.Direction==1?-1:actor.Direction==3?1:0);
        var y=actor.Y+(actor.Direction==2?-1:actor.Direction==0?1:0);
        if(ResourceAt(x,y) is not {} node)return null;
        if(node.MatchesTool(tool))return node.Id;
        // Rare overlapping metadata must retain the original tool-filtered lookup.
        return Resources.FirstOrDefault(r=>r.X==x && r.Y==y && r.MatchesTool(tool))?.Id;
    }
    public bool CanOpenDoor(int x,int y) => PortalAt(x,y)?.IsOrdinaryDoor==true;
    public bool CanStep(int fromX,int fromY,int x,int y,WorldDoors doors,bool planDoorOpening=false,Func<MapPortal,bool>? portalEligibility=null)
    {
        var dx=x-fromX;var dy=y-fromY;
        if(Math.Abs(dx)+Math.Abs(dy)!=1 || fromX<0 || fromY<0 || fromX>=Width || fromY>=Height)return false;
        if(!CanWalk(x,y,doors) && !(planDoorOpening && (CanOpenDoor(x,y) || PortalAt(x,y) is {} gate && portalEligibility?.Invoke(gate)==true)))return false;
        int TypeAt(int a,int b)=>PortalAt(a,b) is not null?0:TileTypes.GetValueOrDefault((a,b));
        var direction=dx<0?1:dx>0?3:dy<0?2:0;
        return WorldTileRules.CanCross(TypeAt(fromX,fromY),TypeAt(x,y),direction);
    }
    // Server placement may use restricted arrival terrain; validate the exit separately.
    public bool CanLeave(int x,int y) => x>=0 && y>=0 && x<Width && y<Height;
    public bool CanWalk(int x,int y,WorldDoors doors) => x>=0 && y>=0 && x<Width && y<Height
        && (PortalAt(x,y) is {} portal
            ? doors.IsOpen(x,y,portal.StartsOpen) : CanWalk(x,y));
    // Official collision checks the server-owned open state for every portal type
    // (0.4.57: 0x468147..0x468170). Key/quest gates remain closed until confirmed.
    // Official Mapswitch constructor (0.4.58: 0x783041..0x78305f) starts
    // types outside 3..8 open; retain the known passage types 0/1/2/9.
    public bool CanWalk(int x,int y) => x >= 0 && y >= 0 && x < Width && y < Height && !RestrictedTiles.Contains((x,y));
    // The live-verified Aeven Bank vault (7,7), map21, uses current tile type69.
    public bool IsLocker(int x,int y)=>TileTypes.GetValueOrDefault((x,y))==69 && PortalAt(x,y) is null;
    public static WorldMap Load(byte[] data,bool usesResourceReferences=false)
        =>Load(data,usesResourceReferences,null);

    internal static WorldMap Load(byte[] data,bool usesResourceReferences,ResourceCatalog? catalog)
    {
        if (data.Length < 135 || !data.AsSpan(0, 3).SequenceEqual("EMF"u8))
            throw new InvalidDataException("Invalid current map header.");
        // EMF 0.4.61 adds a header byte before the footprint and movement fields.
        var shift = data[9] == 62 ? 1 : 0;
        if (data.Length < 135 + shift || data[7] != 1 || data[8] != 5 || data[132 + shift] is not (1 or 2 or 3))
            throw new InvalidDataException("Unsupported map version or compression.");
        var width = EoWire.Number(data.AsSpan(11,1)) + 1;
        var height = EoWire.Number(data.AsSpan(12,1)) + 1;
        if (width > 250 || height > 250) throw new InvalidDataException("Map dimensions exceed client limits.");
        var nameBytes = data.AsSpan(14,48); var end = nameBytes.IndexOf((byte)255);
        var name = Encoding.Latin1.GetString(end >= 0 ? nameBytes[..end] : nameBytes);
        var fill = EoWire.Number(data.AsSpan(62,2));
        var reader = new MapReader(data, 134 + shift);
        var restricted = new HashSet<(int,int)>();
        var portals = new List<MapPortal>();
        var tileTypes = new Dictionary<(int,int),int>();
        void RestrictedRows(int size, bool warp = false)
        {
            var rows = reader.Number();
            if (rows > height) throw new InvalidDataException("Invalid special-tile rows.");
            for (var r=0;r<rows;r++)
            {
                var y=reader.Number(); var count=reader.Number();
                if (y>=height || count>width) throw new InvalidDataException("Invalid special-tile row.");
                for (var i=0;i<count;i++)
                {
                    var x=reader.Number();
                    var type=reader.Number();
                    var key=0; var minimumLevel=0; var destination=0;var flags=0;
                    if (warp)
                    {
                        reader.Skip(1); key=reader.Number(2); reader.Skip(1); minimumLevel=reader.Number(); reader.Skip(1); destination=reader.Number(2);
                        reader.Skip(2);flags=reader.Number();reader.Skip(size-13);
                    }
                    else reader.Skip(size-2);
                    if (x>=width) throw new InvalidDataException("Invalid special tile.");
                    if (warp)
                    {
                        // 0.4.61 inserted global key doors after personal key doors.
                        // Keep existing gameplay kinds stable for routing and interaction.
                        var shared=shift!=0 && type==4;
                        if(shift!=0 && type is >=4 and <=10)type--;
                        portals.Add(new(x,y,type,key,minimumLevel,destination){Flags=flags,SharedKeyDoor=shared});
                    }
                    if (!warp) tileTypes[(x,y)]=type;
                    if (warp)
                    {
                        // Official portal loading clears both underlying collision flags.
                        restricted.Remove((x,y));
                        if(!WorldTileRules.PortalStartsOpen(type))restricted.Add((x,y));
                    }
                    else if(!WorldTileRules.CanOccupy(type))restricted.Add((x,y));
                }
            }
        }
        RestrictedRows(2);
        // Current45d530 stores definition, local instance key, X/Y from each placement (19 bytes in 0.4.61, previously 18).
        var npcPlacements=new List<MapNpcPlacement>();
        var npcPlacementCount=reader.Number();
        for(var i=0;i<npcPlacementCount;i++)
        {
            var x=reader.Number();var y=reader.Number();var definition=reader.Number(2);var instance=reader.Number();reader.Skip(13 + shift);
            if(x<width && y<height && definition>0)npcPlacements.Add(new(x,y,definition,instance));
        }
        reader.Array(8); RestrictedRows(18,warp:true);
        // Official 45d530 -> 468628: thirteen-byte physical lever/dial records.
        var mechanisms=new List<MapMechanism>();var mechanismTiles=new HashSet<(int,int)>();
        var mechanismCount=reader.Number();
        for(var i=0;i<mechanismCount;i++)
        {
            var x=reader.Number();var y=reader.Number();var id=reader.Number();
            var flags=reader.Number();var behavior=reader.Number();var operand1=reader.Number(2);
            reader.Skip(3);var operand2=reader.Number(2);var operand3=reader.Number();
            if(x<width && y<height && mechanismTiles.Add((x,y)))
                mechanisms.Add(new(x,y,id,flags,behavior,operand1,operand2,operand3));
        }
        // Original 46141a–461864: Y rows of four-byte timed object records.
        var traps=new List<MapTrap>();
        var trapRows=reader.Number();
        for(var row=0;row<trapRows;row++)
        {
            var y=reader.Number();var cells=reader.Number();
            for(var cell=0;cell<cells;cell++)
            {
                var x=reader.Number();var kind=reader.Number();var timing=reader.Number();var mode=reader.Number();
                if(x<width && y<height)traps.Add(MapTrap.Decode(x,y,kind,timing,mode));
            }
        }
        reader.Array(0);
        // Current46152b..461a2e: sequential resource IDs and17-byte records.
        // Active shadow/overlay/object graphics occupy byte offsets5,7,9.
        var resources=new List<MapResource>();
        var resourceCount=reader.Number();
        for(var id=0;id<resourceCount;id++)
        {
            var x=reader.Number();var y=reader.Number();var type=reader.Number();
            if(usesResourceReferences)
            {
                var reference=reader.Number(2);
                if(x<width && y<height && catalog?.Resolve(reference,id,x,y) is {} node)
                    resources.Add(node);
                continue;
            }
            reader.Skip(2);
            var shadow=reader.Number(2);var overlay=reader.Number(2);var obj=reader.Number(2);var item=reader.Number(2);reader.Skip(3);var capacity=reader.Number();
            // Shipped map 1331 contains resource records outside its 55x55 bounds.
            // They cannot be interacted with, but must not prevent world entry.
            // Consume every full record and retain its original server-facing ID;
            // filtering must never renumber the remaining gathering nodes.
            if(x<width && y<height)resources.Add(new(id,x,y,type){ActiveShadowGraphic=shadow,ActiveOverlayGraphic=overlay,ActiveObjectGraphic=obj,ItemId=item,Capacity=capacity});
        }
        reader.Array(4);
        var chests=new List<MapChest>();
        var chestCount=reader.Number();
        for(var i=0;i<chestCount;i++)
        {
            var x=reader.Number();var y=reader.Number();var type=reader.Number();var key=reader.Number(2);reader.Skip(8);
            if(x<width && y<height)
            {
                // Multiple spawn records can refer to the same physical chest;
                // official 0x467aac updates its metadata in place.
                var existing=chests.FindIndex(c=>c.X==x && c.Y==y);
                if(existing>=0)chests[existing]=new(x,y,type,key);else chests.Add(new(x,y,type,key));
            }
        }
        reader.Array(4); reader.Array(4);
        // 0.4.58 adds a count-prefixed 12-byte section before compressed graphics.
        // Official 0x461f86..0x462041; the expanded graphic layout stays unchanged.
        if(data[9]>=59) reader.Array(12);
        var tail = data.AsSpan(reader.Position);
        var graphics = data[132 + shift] switch { 2 => Expand(tail), 3 => ExpandDictionary(tail), _ => tail.ToArray() };
        reader = new MapReader(graphics, 1);
        reader.Rows(3); reader.Rows(3); reader.Skip(1);
        var layers = new IReadOnlyList<MapTile>[14];
        for (var layer = 0; layer < layers.Length; layer++)
        {
            var tiles = new List<MapTile>();
            var seen = new HashSet<(int,int)>();
            var rows = reader.Number();
            if (rows > height) throw new InvalidDataException("Invalid graphic row count.");
            for (var r = 0; r < rows; r++)
            {
                var y = reader.Number(); var count = reader.Number();
                if (y >= height || count > width) throw new InvalidDataException("Invalid graphic row.");
                for (var i = 0; i < count; i++)
                {
                    var x = reader.Number(); var graphic = reader.Number(2);
                    // Raised tiles carry an additional elevation byte (official 0x4639d7).
                    var elevation = layer == 3 ? reader.Number() : 0;
                    if (x >= width || !seen.Add((x,y))) throw new InvalidDataException("Invalid or duplicate map tile.");
                    tiles.Add(new(x,y,graphic,elevation));
                }
            }
            layers[layer] = tiles.AsReadOnly();
        }
        var switches=ReadSwitchTiles(reader,width,height);
        var signs=ReadSigns(reader,width,height,out var banners,out var ambientEffects);
        // Current45ea36..45ea90 reads zero-based EMF104;6bf353 requires type3.
        // 45d530 reads 1-based string positions6e/6f for MIDI and70–72 for loops.
        // Current EMF header, official 45d530: encoded ID, X and Y at offsets 125–127 (including the cursor advance at 45dfdf).
        var point=new MapSpawnPoint(EoWire.Number(data.AsSpan(125 + shift,1)),EoWire.Number(data.AsSpan(126 + shift,1)),EoWire.Number(data.AsSpan(127 + shift,1)));
        var restrictions=EoWire.Number(data.AsSpan(78 + shift,1));
        var footprintGraphics=new List<(int Graphic,int Kind)>(4);
        for(var at=64;at<76;at+=3)
        {
            var graphic=EoWire.Number(data.AsSpan(at,2));
            if(graphic==0)break;
            footprintGraphics.Add((graphic,EoWire.Number(data.AsSpan(at+2,1))+1));
        }
        return new(name,width,height,fill,layers) {NpcPlacements=npcPlacements.AsReadOnly(),SpawnPoint=point.Id>0 && point.X<width && point.Y<height?point:null,Traps=traps.Count==0?Array.Empty<MapTrap>():traps.AsReadOnly(),Mechanisms=mechanisms.AsReadOnly(),SwitchTiles=switches,Signs=signs,AreaBanners=banners,AmbientEffects=ambientEffects,BlocksFastTravel=restrictions>=16,BlocksGroundDrops=(restrictions&4)!=0,AllowsPlayerGhostWalk=(EoWire.Number(data.AsSpan(79 + shift,1))&4)!=0,MutesPlayerSteps=(EoWire.Number(data.AsSpan(79 + shift,1))&2)!=0,TerrainMovementMode=EoWire.Number(data.AsSpan(77 + shift,1)),DefaultFootprintKind=EoWire.Number(data.AsSpan(76 + shift,1)),FootprintGraphics=footprintGraphics.AsReadOnly(),AllowsAnyChairSide=(EoWire.Number(data.AsSpan(80 + shift,1))&1)!=0,RestrictsInvitationsInGhostMode=(restrictions&2)!=0,AuthoredWeather=new(EoWire.Number(data.AsSpan(95 + shift,1)),EoWire.Number(data.AsSpan(96 + shift,1))),LightMode=EoWire.Number(data.AsSpan(99 + shift,1)),BrightLight=EoWire.Number(data.AsSpan(101 + shift,1)),AmbientLight=EoWire.Number(data.AsSpan(102 + shift,1)),EntityLightPercent=Math.Clamp(EoWire.Number(data.AsSpan(103 + shift,1)),0,100),MusicId=EoWire.Number(data.AsSpan(110 + shift,1)),MusicControl=EoWire.Number(data.AsSpan(111 + shift,1)),AmbientLoops=new(EoWire.Number(data.AsSpan(112 + shift,1)),EoWire.Number(data.AsSpan(113 + shift,1)),EoWire.Number(data.AsSpan(114 + shift,1))),PlayerCombatAllowed=EoWire.Number(data.AsSpan(104 + shift,1))==3,RestrictedTiles=restricted,TileTypes=tileTypes,Portals=portals.AsReadOnly(),Resources=resources.AsReadOnly(),Chests=chests.AsReadOnly()};
    }

    private static IReadOnlyDictionary<(int,int),MapSwitchTile> ReadSwitchTiles(MapReader reader,int width,int height)
    {
        var tiles=new Dictionary<(int,int),MapSwitchTile>();
        if(reader.Remaining==0)return tiles;
        int rows=reader.Number();
        for(int i=0;i<rows;i++)
        {
            int y=reader.Number(),count=reader.Number();
            for(int j=0;j<count;j++)
            {
                int x=reader.Number(),packed=reader.Number(2);
                int id=packed%10000;
                if(x<width && y<height && id is >0 and <1000)tiles[(x,y)]=new(id,packed>=10000);
            }
        }
        return tiles;
    }

    // 4664xx–4669fd, after the last scenery layer: sparse effect cells, nine-byte map records, then signs.
    private static IReadOnlyList<MapSign> ReadSigns(MapReader reader,int width,int height,out IReadOnlyList<MapAreaBanner> banners,out IReadOnlyList<MapAmbientEffect> ambientEffects)
    {
        banners=[];ambientEffects=[];
        if(reader.Remaining==0)return [];
        var emitters=new List<MapAmbientEffect>();
        int rows=reader.Number();
        for(int row=0;row<rows;row++)
        {
            int y=reader.Number(),cells=reader.Number();
            for(int cell=0;cell<cells;cell++)
            {
                int x=reader.Number(),kind=reader.Number(),parameter=reader.Number(),size=reader.Number(),strength=reader.Number();
                int first=reader.Number(),last=reader.Number(),condition=reader.Number(),value=reader.Number(),range=reader.Number();
                int offsetX=reader.Number()-120,offsetY=reader.Number(),placement=reader.Number();
                int secondary=reader.Number(),secondarySize=reader.Number(),secondaryStrength=reader.Number();
                emitters.Add(new(x,y,kind,parameter,size,strength,first,last,condition,value,range,offsetX,offsetY,placement,secondary,secondarySize,secondaryStrength));
            }
        }
        ambientEffects=emitters.AsReadOnly();
        if(reader.Remaining==0)return [];
        int bannerCount=reader.Number();
        if(bannerCount>0)
        {
            var parsed=new List<MapAreaBanner>(bannerCount);
            for(int i=0;i<bannerCount;i++)
                parsed.Add(new(reader.Number(),reader.Number(),reader.Number(),reader.Number(2),reader.Number(2),reader.Number(2)));
            banners=parsed.AsReadOnly();
        }
        if(reader.Remaining==0)return [];
        int count=reader.Number();
        if(count==0)return [];
        var signs=new List<MapSign>(count);
        for(int i=0;i<count;i++)
        {
            int x=reader.Number(),y=reader.Number(),quest=reader.Number(2),flags=reader.Number();
            int picture=reader.Number(2),titleLength=reader.Number(),messageLength=reader.Number(2);
            string title=reader.Text(titleLength),message=reader.Text(messageLength);
            if(x<width && y<height)signs.Add(new(x,y,flags>>2,quest,picture,flags%4,title,message));
        }
        return signs.AsReadOnly();
    }

    // Official 0x721814 initializes literal codes 0..255 and reads big-endian shorts.
    public static byte[] ExpandDictionary(ReadOnlySpan<byte> source)
    {
        if (source.Length < 2 || source.Length%2 != 0) throw new InvalidDataException("Truncated dictionary-compressed map.");
        var previous = (source[0]<<8)|source[1];
        if (previous > 255) throw new InvalidDataException("Invalid initial map dictionary code.");
        // Each dictionary phrase is already contiguous in the decoded output:
        // previous phrase + the next phrase's first byte. Keep offsets/lengths
        // instead of allocating and copying a separate array for every entry.
        var codes=source.Length/2;var capacity=(int)Math.Min(65536L,255L+codes);
        var starts=new int[capacity];var lengths=new int[capacity];var next=256;
        var previousStart=0;var previousLength=1;var output=new List<byte>{(byte)previous};
        for(var i=2;i<source.Length;i+=2)
        {
            var code=(source[i]<<8)|source[i+1];
            if(code>next)throw new InvalidDataException("Invalid map dictionary code.");
            var length=code<256?1:code==next?previousLength+1:lengths[code];
            if(output.Count>16_000_000-length)throw new InvalidDataException("Expanded map is too large.");
            var offset=output.Count;output.EnsureCapacity(offset+length);
            System.Runtime.InteropServices.CollectionsMarshal.SetCount(output,offset+length);
            var bytes=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(output);
            if(code<256)bytes[offset]=(byte)code;
            else if(code==next)
            {
                bytes.Slice(previousStart,previousLength).CopyTo(bytes[offset..]);
                bytes[offset+previousLength]=bytes[previousStart];
            }
            else bytes.Slice(starts[code],length).CopyTo(bytes[offset..]);
            if(next<65536){starts[next]=previousStart;lengths[next]=previousLength+1;next++;}
            previousStart=offset;previousLength=length;
        }
        return output.ToArray();
    }

    public static byte[] Expand(ReadOnlySpan<byte> source)
    {
        // Official decoder 0x721600: FF, raw backward distance, raw copy length.
        var output = new List<byte>();
        for (var i = 0; i < source.Length; i++)
        {
            if (output.Count > 16_000_000 - 255) throw new InvalidDataException("Expanded map is too large.");
            if (source[i] != 255) { output.Add(source[i]); continue; }
            if (i + 2 >= source.Length) throw new InvalidDataException("Truncated map back-reference.");
            var distance = source[++i]; var count = source[++i];
            if (distance == 0 || distance > output.Count || count == 0)
                throw new InvalidDataException("Invalid map back-reference.");
            for (var n = 0; n < count; n++) output.Add(output[output.Count - distance]);
        }
        return output.ToArray();
    }

    private sealed class MapReader(byte[] data, int position)
    {
        public int Position { get; private set; } = position;
        public int Remaining=>data.Length-Position;
        public string Text(int length)
        {
            int start=Position;Skip(length);return Encoding.Latin1.GetString(data,start,length);
        }
        public int Number(int width = 1)
        {
            var start = Position; Skip(width);
            return EoWire.Number(data.AsSpan(start,width));
        }
        public void Skip(int count)
        {
            if (count < 0 || count > data.Length - Position) throw new InvalidDataException("Truncated map data.");
            Position += count;
        }
        public void Array(int size) { var count = Number(); Skip(count * size); }
        public void Rows(int size)
        {
            var count = Number();
            for (var i = 0; i < count; i++) { Number(); var cells = Number(); Skip(cells * size); }
        }
    }
}

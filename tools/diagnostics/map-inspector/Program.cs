using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

if(args.Contains("--help") || args.Length==0)
{Console.WriteLine("Offline only: --map FILE.emf --map-id ID --output FILE.html [--from X,Y --to X,Y] [--history mining-history.json --definition ID] [--snapshot FILE.json] [--demo]. No session or socket is created. Snapshot: {mapId, width, height, openDoors:[[x,y]], occupied:[[x,y]]}. Portals are excluded from transit, except an explicit destination.");return;}
var options=new Dictionary<string,string>();
for(var i=0;i<args.Length;i++)
{
    if(args[i]=="--demo"){options.Add(args[i],"true");continue;}
    if(!new[]{"--map","--map-id","--output","--from","--to","--history","--definition","--snapshot"}.Contains(args[i]) || i+1==args.Length)throw new ArgumentException("Unknown or missing option.");
    options.Add(args[i],args[++i]);
}
var demo=options.ContainsKey("--demo");
var map=demo?new WorldMap("Synthetic routing fixture",16,12,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
{RestrictedTiles=Enumerable.Range(0,10).Where(y=>y!=7).Select(y=>(8,y)).ToHashSet(),Resources=[new(0,12,3,3){Capacity=1}],Portals=[new(2,9,0,DestinationMapId:2)]}:WorldMap.Load(File.ReadAllBytes(options["--map"]));
var id=int.Parse(options.GetValueOrDefault("--map-id",demo?"1":"0"));if(id<=0)throw new ArgumentException("Positive map ID required.");
(int X,int Y) Tile(string text)
{var pair=text.Split(',');if(pair.Length!=2 || !int.TryParse(pair[0],out var x) || !int.TryParse(pair[1],out var y) || x<0 || y<0 || x>=map.Width || y>=map.Height)throw new ArgumentException("Tile outside map.");return(x,y);}
var doors=new WorldDoors();var occupied=new HashSet<(int,int)>();var learned=new HashSet<(int,int)>();var snapshot=false;
if(options.TryGetValue("--snapshot",out var snapshotPath))
{
    using var doc=JsonDocument.Parse(File.ReadAllText(snapshotPath));var s=doc.RootElement;
    if(s.GetProperty("mapId").GetInt32()!=id || s.GetProperty("width").GetInt32()!=map.Width || s.GetProperty("height").GetInt32()!=map.Height)throw new InvalidDataException("Snapshot/map identity mismatch.");
    foreach(var field in new[]{"openDoors","occupied"})foreach(var row in s.GetProperty(field).EnumerateArray())
    {
        if(row.GetArrayLength()!=2)throw new InvalidDataException("Invalid snapshot tile.");var tile=Tile($"{row[0].GetInt32()},{row[1].GetInt32()}");
        if(field=="occupied")occupied.Add(tile);else
        {doors.Apply([21,213,..EoWire.Number(tile.X,1),..EoWire.Number(tile.Y,1),2]);}
    }
    snapshot=true;
}
int? definition=null;
if(options.TryGetValue("--history",out var historyPath))
{
    definition=int.Parse(options["--definition"]);if(definition<=0)throw new ArgumentException("Positive NPC definition required.");
    using var doc=JsonDocument.Parse(File.ReadAllText(historyPath));
    if(doc.RootElement.GetProperty("pursuitMaps").TryGetProperty($"{id}:{definition}",out var grid))
    {
        if(grid.GetProperty("width").GetInt32()!=map.Width || grid.GetProperty("height").GetInt32()!=map.Height)throw new InvalidDataException("Learned bitmap dimensions do not match map.");
        var bits=Convert.FromHexString(grid.GetProperty("bits").GetString()!);
        if(bits.Length!=(map.Width*map.Height+7)/8)throw new InvalidDataException("Invalid bitmap size.");
        for(var i=0;i<map.Width*map.Height;i++)if((bits[i/8]&(1<<(i%8)))!=0)learned.Add((i%map.Width,i/map.Width));
    }
}
var from=options.TryGetValue("--from",out var f)?Tile(f):((int X,int Y)?)null;
var to=options.TryGetValue("--to",out var t)?Tile(t):((int X,int Y)?)null;
if(from.HasValue!=to.HasValue)throw new ArgumentException("Specify both --from and --to.");
bool Step(int fx,int fy,int x,int y)=>!occupied.Contains((x,y)) && (map.PortalAt(x,y) is null || to==(x,y)) && map.CanStep(fx,fy,x,y,doors);
var path=new List<int[]>();string routeStatus="No route requested";
if(from is {} start && to is {} end)
{
    var route=WorldPathfinder.CompleteRoute(map.Width,map.Height,start.X,start.Y,end.X,end.Y,Step);
    routeStatus=route is null?"Unreachable under supplied geometry/snapshot":$"{route.Path.Steps} steps (shared engine)";
    if(route is not null)path.AddRange(route.Tiles.Select(tile=>new[]{tile.X,tile.Y}));
}
var cells=new List<object>();
for(var y=0;y<map.Height;y++)for(var x=0;x<map.Width;x++)
{
    var blocked=0;foreach(var (dx,dy,d) in new[]{(0,1,0),(-1,0,1),(0,-1,2),(1,0,3)})if(!map.CanStep(x,y,x+dx,y+dy,doors))blocked|=1<<d;
    cells.Add(new{x,y,walk=map.CanWalk(x,y,doors),edges=blocked,portal=map.PortalAt(x,y)?.DestinationMapId,resource=map.ResourceAt(x,y)?.Id,learned=learned.Contains((x,y)),occupied=occupied.Contains((x,y)),type=map.TileTypes.GetValueOrDefault((x,y))});
}
var data=new{mapId=id,map.Name,map.Width,map.Height,snapshot,definition,routeStatus,path,cells};
using var template=typeof(Program).Assembly.GetManifestResourceStream("MapInspectorViewer")!;using var reader=new StreamReader(template);
var output=options["--output"];File.WriteAllText(output,(await reader.ReadToEndAsync()).Replace("/*INSPECTOR_DATA*/",JsonSerializer.Serialize(data)));
File.WriteAllText(Path.ChangeExtension(output,"json"),JsonSerializer.Serialize(data));Console.WriteLine($"{routeStatus}; offline report: {output}");

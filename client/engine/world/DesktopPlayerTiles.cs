using System.Runtime.InteropServices;
using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Stored160/162 player tiles read by5b8de4; independent of body interpolation.</summary>
internal sealed class DesktopPlayerTiles
{
    private readonly record struct Stored(int X,int Y,int TargetX,int TargetY,int Phase);
    private readonly Dictionary<int,Stored> players=[];
    private readonly HashSet<int> seen=[];
    private readonly List<int> removed=[];
    private readonly HashSet<(int,int)> raised=[];
    private readonly List<(int X,int Y)> positions=[];
    private IReadOnlyList<MapTile>[]? layers;
    private long? tick;
    internal ReadOnlySpan<(int X,int Y)> Positions=>CollectionsMarshal.AsSpan(positions);
    internal void Reset(){layers=null;tick=null;players.Clear();positions.Clear();seen.Clear();removed.Clear();raised.Clear();}
    internal void Update(WorldMap map,IReadOnlyCollection<WorldActor>? actors,WorldMotion? motion,double seconds,long now)
    {
        var at=now/100;
        if(!ReferenceEquals(layers,map.Layers) || tick is {} previous && at<previous)
        {
            players.Clear();raised.Clear();positions.Clear();layers=map.Layers;tick=null;
            foreach(var tile in map.Layers[3])if(tile.Graphic!=0)raised.Add((tile.X,tile.Y));
        }
        if(tick==at)return;
        var steps=tick is {} last?(int)Math.Min(2,Math.Max(1,at-last)):1;tick=at;
        positions.Clear();seen.Clear();removed.Clear();
        if(actors is IReadOnlyList<WorldActor> list)
            for(var i=0;i<list.Count;i++)Observe(list[i]);
        else if(actors is not null)foreach(var actor in actors)Observe(actor);
        foreach(var id in players.Keys)if(!seen.Contains(id))removed.Add(id);
        foreach(var id in removed)players.Remove(id);
        void Observe(WorldActor actor)
        {
            if(!seen.Add(actor.Id))return;
            if(!players.TryGetValue(actor.Id,out var stored))stored=new(actor.X,actor.Y,actor.X,actor.Y,-1);
            else if(actor.X!=stored.TargetX || actor.Y!=stored.TargetY)
            {
                var walking=motion?.WalkingFrame(false,actor.Id,seconds) is not null;
                var dash=actor.DashPresentation is {} d && now-d.StartedMilliseconds is >=0 and <WorldDashPresentation.DurationMilliseconds;
                // 5ac468 delays only raised-ground movement facing1/2. Other
                // moves, instant relocations and Dash copy the current tile directly.
                var delayed=walking && !dash && actor.Direction is 1 or 2 && raised.Contains((actor.X,actor.Y)) &&
                    Math.Abs((long)actor.X-stored.TargetX)+Math.Abs((long)actor.Y-stored.TargetY)==1;
                stored=delayed?stored with{TargetX=actor.X,TargetY=actor.Y,Phase=0}:new(actor.X,actor.Y,actor.X,actor.Y,-1);
            }
            else if(stored.Phase>=0)
            {
                var phase=stored.Phase+steps;
                stored=phase>=2?new(stored.TargetX,stored.TargetY,stored.TargetX,stored.TargetY,-1):stored with{Phase=phase};
            }
            players[actor.Id]=stored;positions.Add((stored.X,stored.Y));
        }
    }
}

using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

/// <summary>Tool-only emergency routing through confirmed maps, using shared collision rules.</summary>
public sealed class PlaytestRetreat
{
    private readonly List<int> route=[];
    public HuntNavigationMemory Navigation {get;}=new();
    private HuntNavigationMemory navigation=>Navigation;
    public void RefusedStep(int fx,int fy,int x,int y,long now,int durationMs=15000)=>navigation.Block(fx,fy,x,y,now,durationMs);
    private readonly Dictionary<int,(int X,int Y)> anchors=[];
    public void Observe(int mapId,int x,int y,bool safe)
    {
        if(route.Count==0 || route[^1]!=mapId)
        {
            navigation.Clear();
            var previous=route.LastIndexOf(mapId);
            if(previous>=0)route.RemoveRange(previous+1,route.Count-previous-1);
            else route.Add(mapId);
        }
        if(safe)anchors[mapId]=(x,y);
    }
    public int? Direction(WorldMap map,WorldDoors doors,int x,int y,
        Func<int,int,bool> occupied,Func<int,int,int> exposure,long? timestamp=null)
    {
        var now=timestamp??Environment.TickCount64;
        var creatureExposure=exposure;
        exposure=(tx,ty)=>Math.Max(creatureExposure(tx,ty),PlaytestMapHazards.Exposure(map,tx,ty));
        bool Step(int fx,int fy,int tx,int ty)=>!occupied(tx,ty)
            && !navigation.IsBlocked(fx,fy,tx,ty,now) && map.CanStep(fx,fy,tx,ty,doors);
        var currentExposure=exposure(x,y);
        Span<(int X,int Y,int Direction,int Exposure)> adjacent=stackalloc (int,int,int,int)[4];
        var adjacentCount=0;
        for(var direction=0;direction<4;direction++)
        {
            var nx=x+(direction==1?-1:direction==3?1:0);
            var ny=y+(direction==2?-1:direction==0?1:0);
            if(!Step(x,y,nx,ny) || map.PortalAt(nx,ny) is not null)continue;
            var risk=exposure(nx,ny);
            // A safe adjacent tile has the minimum possible escape cost of one.
            if(risk==0)return direction;
            adjacent[adjacentCount++]=(nx,ny,direction,risk);
        }
        // The visited record owns both cost and exposure: no second per-tile dictionary.
        var costs=new Dictionary<(int X,int Y),(int Cost,int Exposure)>{{(x,y),(0,currentExposure)}};
        int Risk(int tx,int ty)=>costs.TryGetValue((tx,ty),out var known)?known.Exposure:exposure(tx,ty);
        var queue=new PriorityQueue<(int X,int Y,int First,int Cost),int>();
        foreach(var next in adjacent[..adjacentCount])
        {
            var cost=1+Math.Clamp(next.Exposure,0,10000);
            costs[(next.X,next.Y)]=(cost,next.Exposure);
            queue.Enqueue((next.X,next.Y,next.Direction,cost),cost);
        }
        int? progress=null;var leastExposure=currentExposure;
        while(queue.TryDequeue(out var p,out _))
        {
            var known=costs[(p.X,p.Y)];
            if(known.Cost!=p.Cost)continue;
            var risk=known.Exposure;
            if(risk==0)return p.First;
            if(risk<leastExposure){leastExposure=risk;progress=p.First;}
            for(var d=0;d<4;d++)
            {
                var nx=p.X+(d==1?-1:d==3?1:0);var ny=p.Y+(d==2?-1:d==0?1:0);
                if(!Step(p.X,p.Y,nx,ny)
                    || map.PortalAt(nx,ny) is not null)continue;
                var seen=costs.TryGetValue((nx,ny),out var previous);
                var riskAtNext=seen?previous.Exposure:exposure(nx,ny);
                var cost=p.Cost+1+Math.Clamp(riskAtNext,0,10000);
                if(seen && cost>=previous.Cost)continue;
                costs[(nx,ny)]=(cost,riskAtNext);
                queue.Enqueue((nx,ny,p.First,cost),cost);
            }
        }
        // A map can be exposed everywhere; decreasing exposure still makes progress.
        if(progress is not null)return progress;
        var candidates=new List<(int X,int Y)>();
        if(route.Count>0 && anchors.TryGetValue(route[^1],out var anchor) && Risk(anchor.X,anchor.Y)==0)
            candidates.Add(anchor);
        if(route.Count>1)candidates.AddRange(map.Portals.Where(p=>p.DestinationMapId==route[^2]
            && doors.IsOpen(p.X,p.Y,p.StartsOpen)).OrderBy(p=>Math.Abs(p.X-x)+Math.Abs(p.Y-y)).Select(p=>(p.X,p.Y)));
        foreach(var target in candidates)
        {
            if(target==(x,y))continue;
            var direction=PlaytestRoute.NextDirection(map.Width,map.Height,x,y,target.X,target.Y,
                (fx,fy,tx,ty)=>Step(fx,fy,tx,ty)
                    && (map.PortalAt(tx,ty) is null || target==(tx,ty)),Risk);
            if(direction is not null)return direction;
        }
        return null;
    }
}

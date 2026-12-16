using Endless.Apple.World;
namespace Endless.Apple.Playtest;

public readonly record struct HuntSighting(int Id,int X,int Y,double Weight);
public readonly record struct HuntPosition(int X,int Y,int NextX,int NextY,int Steps,double Score,double CurrentScore);

/// <summary>Bounded, deterministic local activity scoring. No world mutation.</summary>
public static class HuntPositioning
{
    private static bool Before((int X,int Y) left,(int X,int Y) right) =>
        left.X<right.X || left.X==right.X && left.Y<right.Y;

    private static (int X,int Y) Adjacent(int x,int y,int direction) => direction switch
    { 0=>(x,y+1),1=>(x-1,y),2=>(x,y-1),_=>(x+1,y) };

    public static HuntPosition? Explore(int width,int height,int x,int y,
        Func<int,int,int,int,bool> canStep,Func<int,int,bool> canStay,
        IReadOnlyDictionary<(int X,int Y),long> visited,long now)
    {
        // Destinations beyond24steps are discarded below, so never expand them.
        var field=WorldPathfinder.DistanceField(width,height,x,y,canStep,maxSteps:24);
        // Compare coarse areas, rather than count every tile as a separate unexplored destination.
        var areas=new Dictionary<(int X,int Y),((int X,int Y) Tile,WorldPathResult Route)>();
        foreach(var (tile,route) in field)
        {
            if(route.Steps==0 || !canStay(tile.X,tile.Y))continue;
            var area=(tile.X/4,tile.Y/4);
            if(!areas.TryGetValue(area,out var prior) || route.Steps<prior.Route.Steps ||
                route.Steps==prior.Route.Steps && Before(tile,prior.Tile))areas[area]=(tile,route);
        }
        HuntPosition? selected=null;
        foreach(var (area,candidate) in areas)
        {
            var (tile,route)=candidate;
            var score=(visited.TryGetValue(area,out var last)?Math.Clamp((now-last)/120000.0,0,1):1)+route.Steps*.01;
            if(route.Direction is not {} d || selected is {} prior &&
                (score<prior.Score || score==prior.Score && !Before(tile,(prior.X,prior.Y))))continue;
            selected=new(tile.X,tile.Y,x+(d==1?-1:d==3?1:0),y+(d==2?-1:d==0?1:0),route.Steps,score,0);
        }
        return selected;
    }

    public static HuntPosition? Choose(int width,int height,int x,int y,IEnumerable<HuntSighting> sightings,
        Func<int,int,int,int,bool> canStep,Func<int,int,bool> canStay)
    {
        var latest=new Dictionary<int,HuntSighting>();
        foreach(var sighting in sightings)
            if(sighting.Weight>0)latest[sighting.Id]=sighting;
        var sources=latest.Values.OrderByDescending(s=>s.Weight).ThenBy(s=>Math.Abs(s.X-x)+Math.Abs(s.Y-y)).ThenBy(s=>s.Id).Take(24).ToArray();
        if(sources.Length==0)return null;
        var reach=WorldPathfinder.DistanceField(width,height,x,y,canStep);
        // Preserve source order and the fifteen distinct representative budget.
        var candidates=new List<(int X,int Y)>();
        var seen=new HashSet<(int X,int Y)>();
        foreach(var source in sources)
        {
            (int X,int Y)? representative=null;
            var steps=int.MaxValue;
            for(var direction=0;direction<4;direction++)
            {
                var tile=Adjacent(source.X,source.Y,direction);
                if(!reach.TryGetValue(tile,out var route) || !canStay(tile.X,tile.Y))continue;
                if(route.Steps<steps || route.Steps==steps &&
                    (representative is null || Before(tile,representative.Value)))
                { representative=tile;steps=route.Steps; }
            }
            if(representative is {} point && seen.Add(point))candidates.Add(point);
            if(candidates.Count==15)break;
        }
        double Score(IReadOnlyDictionary<(int X,int Y),WorldPathResult> field)
        {
            double score=0;
            foreach(var source in sources)
            {
                var nearest=int.MaxValue;
                for(var direction=0;direction<4;direction++)
                    if(field.TryGetValue(Adjacent(source.X,source.Y,direction),out var route))
                        nearest=Math.Min(nearest,route.Steps);
                if(nearest!=int.MaxValue)score+=source.Weight/(1+nearest/4.0);
            }
            return score;
        }
        var baseline=Score(reach);var best=baseline;HuntPosition? selected=null;
        foreach(var tile in candidates)
        {
            if(tile==(x,y) || !reach.TryGetValue(tile,out var travel) || travel.Direction is not {} d)continue;
            var field=WorldPathfinder.DistanceField(width,height,tile.X,tile.Y,canStep);
            var value=Score(field)-travel.Steps*.05;
            if(value<baseline*1.25 || value<baseline+.5 || value<=best)continue;
            best=value;selected=new(tile.X,tile.Y,x+(d==1?-1:d==3?1:0),y+(d==2?-1:d==0?1:0),travel.Steps,value,baseline);
        }
        return selected;
    }
}

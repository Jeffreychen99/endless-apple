namespace Endless.Apple.World;

/// <summary>Bounded four-way route search. Re-plan each confirmed step for moving obstacles.</summary>
public static class WorldPathfinder
{
    // A callback may re-enter routing: take the idle workspace out of the slot
    // until this search completes. Other threads never share mutable search state.
    [ThreadStatic] private static SearchWorkspace? idleSearch;
    private sealed class SearchWorkspace
    {
        public int[] Costs=[];
        public readonly PriorityQueue<(int X,int Y,int First,int Steps,int Cost),(int F,int H,long Order)> Queue=new();
    }

    public static int? NextDirection(int width, int height, int x, int y, int targetX, int targetY,
        Func<int,int,bool> canEnter) => NextDirection(width,height,x,y,targetX,targetY,(_,_,a,b)=>canEnter(a,b));

    public static int? NextDirection(int width,int height,int x,int y,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep)
    {
        return Route(width,height,x,y,targetX,targetY,canStep)?.Direction;
    }

    /// <summary>A* to one exact tile, with an optional bounded exposure penalty. Multi-goal searches retain BFS.</summary>
    public static WorldPathResult? Route(int width,int height,int x,int y,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,Func<int,int,int>? penalty=null)
        =>Search(width,height,x,y,0,targetX,targetY,canStep,attackPosition:false,penalty:penalty)?.Path;

    /// <summary>A* toward a selected creature; stop on a reachable cardinal attack tile, never enter its tile.</summary>
    public static WorldPathResult? AttackPosition(int width,int height,int x,int y,int targetId,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep)
        =>Search(width,height,x,y,targetId,targetX,targetY,canStep,attackPosition:true)?.Path;

    /// <summary>The same route search with its accumulated traversal cost for planning.</summary>
    public static WorldPathCostResult? RouteWithCost(int width,int height,int x,int y,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,Func<int,int,int>? penalty=null)
        =>Search(width,height,x,y,0,targetX,targetY,canStep,attackPosition:false,penalty:penalty);

    /// <summary>Reconstruct a complete immutable diagnostic route from one A* search.
    /// Ordinary step callers retain their existing allocation profile and replan after acknowledgements.</summary>
    public static WorldRoute? CompleteRoute(int width,int height,int x,int y,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,Func<int,int,int>? penalty=null)
    {
        if(width is <1 or >250 || height is <1 or >250 || x<0 || y<0 || x>=width || y>=height
            || targetX<0 || targetY<0 || targetX>=width || targetY>=height)return null;
        var parents=new int[width*height];Array.Fill(parents,-1);
        var found=Search(width,height,x,y,0,targetX,targetY,canStep,false,penalty,parents);
        if(found is not {} result)return null;
        var tiles=new List<(int X,int Y)>();var origin=y*width+x;var current=targetY*width+targetX;
        for(var count=0;count<parents.Length;count++)
        {
            tiles.Add((current%width,current/width));
            if(current==origin){tiles.Reverse();return new(result.Path,result.Cost,tiles.AsReadOnly());}
            current=parents[current];
            if(current<0)break;
        }
        throw new InvalidDataException("Invalid route ancestry.");
    }

    private static WorldPathCostResult? Search(int width,int height,int x,int y,int targetId,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,bool attackPosition,Func<int,int,int>? penalty=null,int[]? parents=null)
    {
        bool Inside(int a,int b)=>a>=0 && b>=0 && a<width && b<height;
        if(width is <1 or >250 || height is <1 or >250 || !Inside(x,y) || !Inside(targetX,targetY))return null;
        var stoppingDistance=attackPosition?1:0;
        int Distance(int a,int b)=>Math.Abs(a-targetX)+Math.Abs(b-targetY);
        int Heuristic(int a,int b)=>Math.Max(0,Distance(a,b)-stoppingDistance);
        var workspace=idleSearch??new SearchWorkspace();idleSearch=null;
        try
        {
        if(workspace.Costs.Length<width*height)workspace.Costs=new int[width*height];
        var costs=workspace.Costs;Array.Fill(costs,int.MaxValue,0,width*height);
        // Stable insertion order preserves directional preference when F/H costs tie.
        var queue=workspace.Queue;
        long order=0;
        costs[y*width+x]=0;queue.Enqueue((x,y,-1,0,0),(Heuristic(x,y),Heuristic(x,y),order++));
        while(queue.TryDequeue(out var p,out _))
        {
            if(p.Cost!=costs[p.Y*width+p.X])continue;
            if(Distance(p.X,p.Y)==stoppingDistance)
                return new(new(targetId,p.Steps,p.First<0?null:p.First),p.Cost);
            for(var direction=0;direction<4;direction++)
            {
                var nx=p.X+(direction==1?-1:direction==3?1:0);
                var ny=p.Y+(direction==2?-1:direction==0?1:0);
                var minimumCost=p.Cost+1;
                if(!Inside(nx,ny) || (attackPosition && (nx,ny)==(targetX,targetY))
                    || minimumCost>=costs[ny*width+nx] || !canStep(p.X,p.Y,nx,ny))continue;
                // Nonnegative bounded exposure preserves the Manhattan lower bound and int costs.
                var cost=minimumCost+Math.Clamp(penalty?.Invoke(nx,ny)??0,0,10000);
                if(cost>=costs[ny*width+nx])continue;
                if(parents is not null)parents[ny*width+nx]=p.Y*width+p.X;
                costs[ny*width+nx]=cost;var heuristic=Heuristic(nx,ny);
                queue.Enqueue((nx,ny,p.First<0?direction:p.First,p.Steps+1,cost),(cost+heuristic,heuristic,order++));
            }
        }
        return null;
        }
        finally
        {
            workspace.Queue.Clear();
            if(workspace.Queue.EnsureCapacity(0)>16384)workspace.Queue.TrimExcess();
            idleSearch??=workspace;
        }
    }

    /// <summary>Bounded local distance field, retaining the first step to each reachable tile.</summary>
    public static IReadOnlyDictionary<(int X,int Y),WorldPathResult> DistanceField(int width,int height,int x,int y,
        Func<int,int,int,int,bool> canStep,int maxSteps=32,int maxTiles=4096)
    {
        return DistanceField(width,height,[(x,y)],canStep,maxSteps,maxTiles);
    }

    /// <summary>One bounded BFS from all origins. Each tile records the shortest
    /// distance and first direction from its nearest origin, ties in input order.</summary>
    public static IReadOnlyDictionary<(int X,int Y),WorldPathResult> DistanceField(int width,int height,
        ReadOnlySpan<(int X,int Y)> origins,Func<int,int,int,int,bool> canStep,int maxSteps=32,int maxTiles=4096)
    {
        var result=new Dictionary<(int X,int Y),WorldPathResult>();
        if(width is <1 or >250 || height is <1 or >250 || maxTiles<1)return result;
        var queue=new Queue<(int X,int Y)>();
        foreach(var origin in origins)
        {
            if(origin.X<0 || origin.Y<0 || origin.X>=width || origin.Y>=height || result.ContainsKey(origin))continue;
            result[origin]=new(0,0,null);
            if(result.Count>=maxTiles)return result;
            queue.Enqueue(origin);
        }
        while(queue.TryDequeue(out var p))
        {
            var previous=result[p];if(previous.Steps>=maxSteps)continue;
            for(var d=0;d<4;d++)
            {
                var nx=p.X+(d==1?-1:d==3?1:0);var ny=p.Y+(d==2?-1:d==0?1:0);
                if(nx<0 || ny<0 || nx>=width || ny>=height || result.ContainsKey((nx,ny)) || !canStep(p.X,p.Y,nx,ny))continue;
                if(result.Count>=maxTiles)return result;
                result[(nx,ny)]=new(0,previous.Steps+1,previous.Direction ?? d);queue.Enqueue((nx,ny));
            }
        }
        return result;
    }

    /// <summary>Shortest legal route to any goal, including zero steps when already there.</summary>
    public static WorldPathResult? NearestGoal(int width,int height,int x,int y,
        IEnumerable<(int Id,int X,int Y)> goals,Func<int,int,int,int,bool> canStep)
        =>NearestGoalRoutes(width,height,x,y,goals,canStep).Nearest;

    /// <summary>Find nearest and optional preferred goals in one BFS, retaining ordinary tie order.</summary>
    public static WorldGoalRoutes NearestGoalRoutes(int width,int height,int x,int y,
        IEnumerable<(int Id,int X,int Y)> goals,Func<int,int,int,int,bool> canStep,int? preferredId=null)
    {
        bool InBounds(int a,int b)=>a>=0 && b>=0 && a<width && b<height;
        if(width is <1 or >250 || height is <1 or >250 || !InBounds(x,y))return default;
        var destinations=new Dictionary<(int X,int Y),(int Id,bool Preferred)>();
        var needsPreferred=false;
        foreach(var goal in goals)
        {
            if(!InBounds(goal.X,goal.Y))continue;
            var preferred=goal.Id==preferredId;needsPreferred|=preferred;
            if(destinations.TryGetValue((goal.X,goal.Y),out var old))
                destinations[(goal.X,goal.Y)]=(Math.Min(old.Id,goal.Id),old.Preferred || preferred);
            else destinations[(goal.X,goal.Y)]=(goal.Id,preferred);
        }
        if(destinations.Count==0)return default;
        WorldPathResult? nearest=null,preferredRoute=null;
        var seen=new bool[width*height];
        var queue=new Queue<(int X,int Y,int First,int Steps)>();
        queue.Enqueue((x,y,-1,0));seen[y*width+x]=true;
        while(queue.TryDequeue(out var p))
        {
            if(destinations.TryGetValue((p.X,p.Y),out var goal))
            {
                nearest??=new(goal.Id,p.Steps,p.First<0?null:p.First);
                // A shared attack tile can belong to both a lower-ID goal and the preference.
                if(goal.Preferred)preferredRoute??=new(preferredId!.Value,p.Steps,p.First<0?null:p.First);
                if(!needsPreferred || preferredRoute is not null)return new(nearest,preferredRoute);
            }
            for(int direction=0;direction<4;direction++)
            {
                var nx=p.X+(direction==1?-1:direction==3?1:0);
                var ny=p.Y+(direction==2?-1:direction==0?1:0);
                if(!InBounds(nx,ny) || seen[ny*width+nx] || !canStep(p.X,p.Y,nx,ny))continue;
                seen[ny*width+nx]=true;
                queue.Enqueue((nx,ny,p.First<0?direction:p.First,p.Steps+1));
            }
        }
        return new(nearest,preferredRoute);
    }
}

public readonly record struct WorldPathResult(int TargetId,int Steps,int? Direction);
public readonly record struct WorldGoalRoutes(WorldPathResult? Nearest,WorldPathResult? Preferred);
public readonly record struct WorldPathCostResult(WorldPathResult Path,int Cost);

public sealed record WorldRoute(WorldPathResult Path,int Cost,IReadOnlyList<(int X,int Y)> Tiles);

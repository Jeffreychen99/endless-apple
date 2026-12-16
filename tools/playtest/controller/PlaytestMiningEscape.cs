using Endless.Apple.World;
namespace Endless.Apple.Playtest;

/// <summary>Bounded vertex-disjoint routes from a bait tile to open ground.</summary>
public static class PlaytestMiningEscape
{
    private sealed class Edge(int to,int reverse,int capacity)
    {public int To=to,Reverse=reverse,Capacity=capacity;}
    public static bool HasRoom(int width,int height,int x,int y,int required,Func<int,int,int,int,bool> canStep)
    {
        required=Math.Clamp(required,2,3);
        var offsets=new[]{(0,1),(-1,0),(0,-1),(1,0)};
        bool Step(int fx,int fy,int tx,int ty)=>tx>=0 && ty>=0 && tx<width && ty<height && canStep(fx,fy,tx,ty);
        if(x<0 || y<0 || x>=width || y>=height || offsets.Count(d=>Step(x,y,x+d.Item1,y+d.Item2))<required)return false;
        // Most open floor needs no graph: distinct open neighbors are already
        // independent sinks under the same escape definition used below.
        var openNeighbors=0;
        foreach(var (dx,dy) in offsets)
        {
            var nx=x+dx;var ny=y+dy;
            if(Step(x,y,nx,ny) && offsets.Count(d=>Step(nx,ny,nx+d.Item1,ny+d.Item2))>=3
                && ++openNeighbors>=required)return true;
        }
        var field=WorldPathfinder.DistanceField(width,height,x,y,Step,maxSteps:6,maxTiles:129);
        var points=field.Keys.ToArray();
        var ids=points.Select((p,i)=>(p,i)).ToDictionary(v=>v.p,v=>v.i);
        if(!ids.TryGetValue((x,y),out var start))return false;
        var sink=points.Length*2;
        var graph=Enumerable.Range(0,sink+1).Select(_=>new List<Edge>()).ToArray();
        void Add(int from,int to,int capacity)
        {var a=new Edge(to,graph[to].Count,capacity);var b=new Edge(from,graph[from].Count,0);graph[from].Add(a);graph[to].Add(b);}
        foreach(var (point,i) in ids)
        {
            Add(i*2,i*2+1,i==start?required:1);
            var exits=0;
            foreach(var (dx,dy) in offsets)
            {
                var next=(point.X+dx,point.Y+dy);
                if(!Step(point.X,point.Y,next.Item1,next.Item2))continue;
                exits++;
                if(ids.TryGetValue(next,out var j))Add(i*2+1,j*2,required);
            }
            if(i!=start && exits>=3)Add(i*2+1,sink,1);
        }
        var source=start*2+1;
        for(var flow=0;flow<required;flow++)
        {
            var parent=Enumerable.Repeat((-1,-1),graph.Length).ToArray();
            var queue=new Queue<int>();queue.Enqueue(source);parent[source]=(source,-1);
            while(queue.TryDequeue(out var at) && parent[sink].Item1<0)
                for(var e=0;e<graph[at].Count;e++)
                {var edge=graph[at][e];if(edge.Capacity<=0 || parent[edge.To].Item1>=0)continue;parent[edge.To]=(at,e);queue.Enqueue(edge.To);}
            if(parent[sink].Item1<0)return false;
            for(var at=sink;at!=source;)
            {var (from,index)=parent[at];var edge=graph[from][index];edge.Capacity--;graph[at][edge.Reverse].Capacity++;at=from;}
        }
        return true;
    }
}

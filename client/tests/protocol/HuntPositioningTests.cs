using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class HuntPositioningTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        bool Step(int fx,int fy,int x,int y)=>true;
        bool Stay(int x,int y)=>true;
        var cluster=new[]{new HuntSighting(1,9,4,8),new HuntSighting(2,9,6,8),new HuntSighting(3,9,8,8)};
        var plan=HuntPositioning.Choose(20,20,1,6,cluster,Step,Stay);
        Check(plan is not null,"Reachable primary cluster should attract positioning");
        Check(plan!.Value.Score>=plan.Value.CurrentScore*1.25 && plan.Value.Score>=plan.Value.CurrentScore+.5,"Movement needs meaningful improvement");
        Check(Math.Abs(plan.Value.NextX-1)+Math.Abs(plan.Value.NextY-6)==1,"Only propose one cardinal step");
        Check(HuntPositioning.Choose(20,20,1,6,cluster,(_,_,x,_)=>x!=5,Stay) is null,"Wall-separated activity cannot attract movement");
        Check(HuntPositioning.Choose(20,20,1,6,cluster,Step,(_,_)=>false) is null,"Unsafe destinations excluded");
        Check(HuntPositioning.Choose(20,20,1,6,cluster.Select(s=>s with {Weight=0}),Step,Stay) is null,"Contested/expired zero-value activity ignored");
        Check(HuntPositioning.Choose(20,20,1,6,[],Step,Stay) is null,"No history means stay rather than arbitrary patrol");
        var duplicate=HuntPositioning.Choose(20,20,1,6,cluster.Concat(cluster),Step,Stay);
        Check(duplicate==plan,"Repeated sightings of same identity must not inflate score");
        var field=WorldPathfinder.DistanceField(10,10,1,1,(_,_,x,y)=>x!=2 || y==4);
        Check(field[(3,1)].Steps==8,"Distance field follows walking route around wall");
        Check(WorldPathfinder.DistanceField(250,250,0,0,Step,250,100).Count==100,"Search respects tile budget");
        Check(WorldPathfinder.DistanceField(10,10,1,1,Step,1).Count==5,"Search respects distance budget");
        var shortField=WorldPathfinder.DistanceField(10,10,1,1,Step);
        Check(shortField[(3,1)].Direction==3,"Distance field retains first walking direction");
        var expansionChecks=0;
        var boundedExplore=HuntPositioning.Explore(100,100,50,50,(fx,fy,x,y)=>
        {
            Check(Math.Abs(fx-50)+Math.Abs(fy-50)<24,"Exploration never expands beyond its useful horizon");
            expansionChecks++;return true;
        },Stay,new Dictionary<(int,int),long>(),120000);
        Check(boundedExplore is {X:52,Y:72,Steps:24} && expansionChecks==1200,"Bounded exploration preserves deterministic destination and avoids unused expansion");
        var shortExplore=HuntPositioning.Explore(7,1,0,0,
            (fx,fy,x,y)=>y==0 && x>=0 && x<7,(x,y)=>x==3,
            new Dictionary<(int,int),long>(),120000);
        Check(shortExplore is {X:3,Y:0,Steps:3},"Exploration can leave a cramped entrance using a safe short destination");
        var visits=new Dictionary<(int,int),long>();
        for(int a=0;a<25;a++)for(int b=0;b<25;b++)visits[(a,b)]=1000;
        visits.Remove((4,1));
        var explore=HuntPositioning.Explore(100,100,1,1,Step,Stay,visits,1000);
        Check(explore is {} e && (e.X/4,e.Y/4)==(4,1),"Exploration prioritizes an unvisited reachable area");
        Check(explore is {} step && Math.Abs(step.NextX-1)+Math.Abs(step.NextY-1)==1,"Exploration emits one legal step");
        Check(HuntPositioning.Explore(100,100,1,1,Step,(_,_)=>false,visits,1000) is null,"Exploration rejects unsafe destinations");
        Check(HuntPositioning.Explore(100,100,1,1,(_,_,_,_)=>false,Stay,visits,1000) is null,"Exploration cannot invent a route out of enclosed space");
        Check(HuntNavigationMemory.KeepPreferred(20,18),"Minor distance change retains target");
        Check(HuntNavigationMemory.KeepPreferred(20,16),"Switch needs relative and absolute improvement");
        Check(!HuntNavigationMemory.KeepPreferred(20,15),"Substantial saving permits target switch");
        Check(!HuntProgressWatch.BatchReady(0,12,200,220) && !HuntProgressWatch.BatchReady(3,12,200,199), "stationary batch needs an attack and a useful heal");
        Check(HuntProgressWatch.BatchReady(1,12,200,200) && HuntProgressWatch.BatchReady(12,12,200,0), "healing checkpoint and maximum batch both yield");
        Check(!HuntProgressWatch.BatchReady(2,3,null,920) && HuntProgressWatch.BatchReady(3,3,null,0), "fixed attack batch retains its original boundary");
        var progress=new HuntProgressWatch();
        progress.Reset(1000,1,1,null);
        for(var progressStep=1;progressStep<=20;progressStep++)progress.Observe(1000+progressStep*1000,1+progressStep,1,null);
        Check(progress.StallCause(21000,0,false) is null,"Long confirmed pursuit does not hit an attack-health timeout");
        Check(progress.StallCause(34001,0,false)=="movement-progress-timeout","Stationary pursuit is detected");
        Check(progress.StallCause(21001,1,true) is null,"Reaching attack range starts a fresh progress window");
        Check(progress.StallCause(34001,10,true)=="health-progress-timeout","Attacks without target-health progress are detected");
        progress.Observe(34002,21,1,90);
        Check(progress.StallCause(34003,10,true) is null,"Observed damage resets combat stall timer");
        Check(progress.StallCause(34003,40,true)=="attack-limit","Per-fight attack budget remains bounded");
        progress.Reset(40000,1,1,null);
        Check(progress.StallCause(40001,0,false) is null,"New target resets prior stall history");
        var memory=new HuntNavigationMemory();memory.Block(1,1,2,1,1000);
        Check(memory.IsBlocked(1,1,2,1,2000),"Confirmed occupied approach stays excluded briefly");
        Check(!memory.IsBlocked(2,1,1,1,2000),"Approach exclusion is directional");
        var detour=WorldPathfinder.NearestGoal(10,10,1,1,[(0,3,1)],(fx,fy,tx,ty)=>!memory.IsBlocked(fx,fy,tx,ty,2000));
        Check(detour?.Steps==4,"Pathfinder tries an alternative around remembered obstruction");
        Check(!memory.IsBlocked(1,1,2,1,4000),"Block expires after three seconds");
        Check(WorldPathfinder.NearestGoal(10,10,1,1,[(0,3,1)],(fx,fy,tx,ty)=>!memory.IsBlocked(fx,fy,tx,ty,4000))?.Steps==2,"Expired blockage restores shortest path");
        memory.Block(1,1,2,1,5000);memory.Clear();
        Check(!memory.IsBlocked(1,1,2,1,5001),"Scene change can clear remembered approaches");
        memory.Block(1,1,2,1,6000,60000);
        memory.Block(1,1,2,1,7000);
        Check(memory.IsBlocked(1,1,2,1,30000),"Settled refused edge outlives retry and exploration cooldown");
        Check(memory.IsBlocked(1,1,2,1,65999),"Occupancy sightings cannot shorten a refused-edge exclusion");
        Check(!memory.IsBlocked(1,1,2,1,66000),"Refused edges eventually become eligible again");
        var adjacent=WorldPathfinder.AttackPosition(10,10,1,1,7,2,1,(_,_,_,_)=>throw new Exception("Already adjacent requires no path expansion"));
        Check(adjacent is {Steps:0,Direction:null},"A* stops adjacent to occupied enemy");
        var blockedSide=WorldPathfinder.AttackPosition(10,10,1,2,7,4,2,(_,_,a,b)=>(a,b)!=(3,2));
        Check(blockedSide?.Steps==4,"A* finds another attack side when nearest side is blocked");
        Check(WorldPathfinder.AttackPosition(5,5,0,0,7,3,3,(_,_,a,b)=>Math.Abs(a-3)+Math.Abs(b-3)!=1) is null,"Fully enclosed enemy is unreachable");
        Check(WorldPathfinder.AttackPosition(5,5,0,0,7,9,9,Step) is null,"Invalid enemy coordinate rejected");
        var rng=new Random(54321);
        for(int sample=0;sample<40;sample++)
        {
            var walls=new HashSet<(int,int)>();
            for(int a=0;a<12;a++)for(int b=0;b<12;b++)if(rng.NextDouble()<.25)walls.Add((a,b));
            bool Legal(int fx,int fy,int a,int b)=>!walls.Contains((a,b)) && (a,b)!=(10,10);
            var bfs=WorldPathfinder.NearestGoal(12,12,1,1,[(7,10,9),(7,9,10),(7,11,10),(7,10,11)],Legal);
            var astar=WorldPathfinder.AttackPosition(12,12,1,1,7,10,10,Legal);
            Check(astar?.Steps==bfs?.Steps,"A* and BFS agree on shortest attack route through random obstacles");
        }
        var bfsEdges=0;var astarEdges=0;
        var broad=WorldPathfinder.NearestGoal(100,100,1,1,[(7,90,89),(7,89,90),(7,91,90),(7,90,91)],(_,_,_,_)=>{bfsEdges++;return true;});
        var directed=WorldPathfinder.AttackPosition(100,100,1,1,7,90,90,(_,_,_,_)=>{astarEdges++;return true;});
        Check(broad?.Steps==directed?.Steps && astarEdges<bfsEdges,"A* reduces search work on an open distant-target fixture");
        Console.WriteLine($"Distant attack fixture: BFS {bfsEdges} edge checks; A* {astarEdges}.");
        var many=Enumerable.Range(0,24).Select(i=>new HuntSighting(i,15+i%6,10+i/6,2)).ToArray();
        var watch=System.Diagnostics.Stopwatch.StartNew();
        for(var i=0;i<20;i++)HuntPositioning.Choose(100,100,1,1,many,Step,Stay);
        Console.WriteLine($"Synthetic positioning cost: {watch.Elapsed.TotalMilliseconds/20:F2} ms/check (24 sightings).");
        return checks;
    }
}

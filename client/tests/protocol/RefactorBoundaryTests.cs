using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class RefactorBoundaryTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var request=new PendingWorldAction<int>();
        Check(request.Command is null && !request.Sent && !request.IsDue(long.MaxValue),"idle request has no deadline");
        request.Begin(17,100);
        Check(request.Command==17 && !request.Sent && !request.IsDue(10099) && request.IsDue(10100),"queued deadline is inclusive");
        request.MarkSent(500);
        Check(request.Sent && !request.IsDue(10499) && request.IsDue(10500),"dispatch restarts the response budget");
        request.Clear();
        Check(request.Command is null && !request.Sent && !request.IsDue(20000),"completion/cancellation clears all bookkeeping");
        request.Begin(18,20000);
        Check(request.Command==18 && !request.Sent && !request.IsDue(29999),"next generation cannot inherit sent state");
        var scheduler=new SessionWorkScheduler();var idle=new TaskCompletionSource().Task;
        async Task<SessionWork> Select(Task reading,Task input,Task movement,Task transition,Task pickup,Task tick)
        {await scheduler.WaitAsync(reading,input,movement,transition,pickup,tick);return scheduler.TakeReady();}
        for(var round=0;round<3;round++)for(var slot=0;slot<6;slot++)
            Check(await Select(Task.CompletedTask,Task.CompletedTask,Task.CompletedTask,
                Task.CompletedTask,Task.CompletedTask,Task.CompletedTask)==(SessionWork)slot,"scheduler serves every continuously-ready source");
        Check(await Select(idle,idle,idle,idle,Task.CompletedTask,idle)==SessionWork.PickupTimeout,"only ready work wins");
        var map=new WorldMap("Retreat memoization",30,30,0,
            Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var retreat=new PlaytestRetreat();var doors=new WorldDoors();
        var calls=new Dictionary<(int,int),int>();
        int Risk(int x,int y){calls[(x,y)]=calls.GetValueOrDefault((x,y))+1;return 10;}
        Check(retreat.Direction(map,doors,15,15,(_,_)=>false,Risk) is null,"uniform exposure retains no-improvement outcome");
        Check(calls.Count==900 && calls.Values.All(v=>v==1),"each exposure computed once per search");
        Check(retreat.Direction(map,doors,15,15,(_,_)=>false,(x,y)=>x==16&&y==15?0:10)==3,"later search sees newly safe terrain");
        var portalMap=map with {Portals=[new(16,15,0,DestinationMapId:2)]};
        Check(retreat.Direction(portalMap,doors,15,15,(_,_)=>false,(x,y)=>x==16&&y==15?0:10) is null,"safe portal cannot be crossed during local escape");
        Check(retreat.Direction(map,doors,15,15,(_,_)=>true,(_,_)=>0) is null,"occupancy remains authoritative");
        return checks;
    }
}

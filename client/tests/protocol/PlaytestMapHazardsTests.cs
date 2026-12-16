using Endless.Apple.Playtest;
using Endless.Apple.World;
internal static class PlaytestMapHazardsTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var floor=new WorldMap("Synthetic",7,7,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var map=floor with {Traps=[new(3,3,0,3,0,8,0,0,0)]};
        Check(!PlaytestMapHazards.IsSpike(floor,3,3),"ordinary map remains unchanged");
        Check(PlaytestMapHazards.IsSpike(map,3,3),"authored spike is hazardous while retracted");
        Check(!PlaytestRestSite.IsTerrain(map,3,3),"spike is never a resting destination");
        Check(PlaytestRestSite.IsTerrain(map,2,3),"neighboring clear floor remains usable");
        Check(PlaytestMapHazards.IsSpike(map with {AmbientVariant=4},3,3),"phase-only snapshot retains hazard identity");
        Check(!PlaytestMapHazards.IsSpike(map with {Traps=[]},3,3),"new trap layer invalidates cached coordinates");
        var room=new SpikeRoomRecovery();
        room.Observe(665,1,45,46,426,890,true,0);
        room.Observe(665,1,45,46,426,890,true,11000);
        Check(!room.Regenerating,"quiet alone does not justify resting on spikes");
        room.Observe(665,1,45,46,461,890,true,15000);
        Check(room.Regenerating,"observed stationary healing permits holding current spike-room tile");
        room.Observe(665,1,45,46,400,890,true,15500);
        Check(!room.Regenerating,"damage invalidates stationary evidence");
        room.Observe(665,1,45,46,435,890,true,31000);
        room.Observe(665,1,44,46,435,890,true,31100);
        Check(!room.Regenerating,"another tile needs fresh evidence");
        room.Observe(666,2,44,46,470,890,true,48000);
        Check(!room.Regenerating,"Hall combat cannot inherit spike-room recovery");
        room.Observe(665,3,45,46,590,890,true,50000);
        room.Observe(665,3,45,46,590,890,true,80000);
        Check(!room.CanHold,"a quiet tile alone is insufficient");
        room.Observe(665,3,45,46,590,890,true,80100,true);
        Check(room.CanHold,"trapped player can sit without first regenerating while standing");
        room.Observe(665,3,45,46,412,890,true,80200,true);
        Check(!room.CanHold,"new damage revokes the trapped hold");
        var retreat=new PlaytestRetreat();
        Check(retreat.Direction(map,new(),3,2,(_,_)=>false,(_,_)=>0)!=0,"escape selects clear floor before adjacent spike");
        var corridors=map with {RestrictedTiles=new HashSet<(int,int)>{(2,2),(3,1),(4,2)}};
        Check(retreat.Direction(corridors,new(),3,2,(_,_)=>false,(_,_)=>0)==0,"necessary spike crossing remains available as emergency fallback");
        Check(RetreatThreatRules.ActiveHealthFloor(296,0,563,300001)==296,"historical fatal travel hit does not block a healthy later approach");
        Check(RetreatThreatRules.ActiveHealthFloor(296,0,415,0)==830,"fresh large hit still enforces two-hit escape margin");
        Check(PlaytestRoute.NextDirection(7,7,3,2,3,4,(_,_,_,_)=>true,(x,y)=>PlaytestMapHazards.Exposure(map,x,y))!=0,
            "ordinary travel prefers a clear detour over the direct spike");
        Check(PlaytestMovementRecovery.TravelHealthFloor(296,228,0)==456,"ordinary crossing retains its original two-hit margin without adding a second reserve");
        Check(PlaytestMovementRecovery.TravelHealthFloor(296,563,6000)==296,"stale historical hit does not block recovered travel");
        Check(PlaytestMovementRecovery.TravelHealthFloor(296,415,0)==830,"recent large hit still requires two-hit margin");
        return checks;
    }
}

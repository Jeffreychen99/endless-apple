using Endless.Apple.World;
using Endless.Apple.Playtest;
internal static class RecoveryExitTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var map=new WorldMap("Room exit",12,12,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
            {Portals=[new(5,8,0,DestinationMapId:2),new(6,8,0,DestinationMapId:2),new(5,6,0,DestinationMapId:3)]};
        bool Step(int fx,int fy,int x,int y)=>map.CanStep(fx,fy,x,y,new());
        var plan=PlaytestRecoveryExit.Route(map,5,5,2,Step,(_,_)=>0);
        Check(plan is not null && plan.Tiles[^1] is (5,8) or (6,8),"exit must reach the explicitly selected adjacent map");
        Check(!plan!.Tiles.Contains((5,6)),"route cannot cross an unrelated doorway");
        Check(PlaytestRecoveryExit.Route(map,5,5,99,Step,(_,_)=>0) is null,"unknown exit never guesses another map");
        Check(PlaytestRecoveryExit.Route(map,5,5,2,(_,_,_,_)=>false,(_,_)=>0) is null,"blocked exit waits without invented movement");
        return checks;
    }
}

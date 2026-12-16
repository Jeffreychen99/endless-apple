using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class CornerEscapeTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var guards=new[]{(X:2,Y:4),(X:7,Y:0),(X:1,Y:6)};
        var blocks=new HashSet<(int,int)>{(2,5),(5,2),(1,2),(0,1),(1,7),(1,1),(4,5),(5,3)};
        var map=new WorldMap("Pack escape",8,8,0,Enumerable.Range(0,14)
            .Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        bool Occupied(int x,int y)=>blocks.Contains((x,y)) || guards.Contains((x,y));
        int Broad(int x,int y)=>guards.Sum(g=>Math.Max(0,13-Math.Abs(g.X-x)-Math.Abs(g.Y-y))*8);
        Check(new PlaytestRetreat().Direction(map,new(),3,3,Occupied,Broad)==0,
            "old broad hunt gradient enters adjacent melee despite another exit");
        Check(PlaytestMiningRecovery.EmergencyDirection(new(),map,new(),3,3,Occupied,guards)==3,
            "shared acute-risk escape chooses the exit with immediate separation");
        Check(PlaytestMiningRecovery.EmergencyDirection(new(),map,new(),3,3,(_,_)=>true,guards) is null,
            "blocked retreat never walks through occupied enemies");
        Check(PlaytestMiningRecovery.EmergencyDirection(new(),map,new(),3,3,
            (x,y)=>(x,y)!=(3,4),[(2,4),(7,0),(7,1)])==0,
            "only legal escape remains available even if exposed");
        return checks;
    }
}

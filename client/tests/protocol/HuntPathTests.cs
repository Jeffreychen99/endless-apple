using Endless.Apple.World;

internal static class HuntPathTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        // The goal two squares east is behind a wall; the farther southern goal is quicker.
        bool Step(int fx,int fy,int x,int y)=>x!=2 || y==5;
        var nearest=WorldPathfinder.NearestGoal(7,7,1,1,[(1,3,1),(2,1,5)],Step);
        Check(nearest is {TargetId:2,Steps:4,Direction:0},"choose actual reachable distance, not Manhattan distance");
        // Two approach squares for the same enemy: compare both, not first reachable.
        var approach=WorldPathfinder.NearestGoal(7,7,1,1,[(9,3,1),(9,1,5)],Step);
        Check(approach is {TargetId:9,Steps:4,Direction:0},"shortest approach wins regardless of goal order");
        var blocked=WorldPathfinder.NearestGoal(7,7,1,1,[(1,3,1),(2,1,5)],(_,_,x,_)=>x!=2);
        Check(blocked is {TargetId:2,Steps:4},"unreachable nearest candidate is ignored");
        Check(WorldPathfinder.NearestGoal(5,5,1,1,[(1,3,1)],(_,_,x,_)=>x!=2) is null,"no reachable goal stays unknown");
        Check(WorldPathfinder.NearestGoal(5,5,1,1,[(1,1,1)],(_,_,_,_)=>false) is {Steps:0,Direction:null},"already adjacent needs no movement");
        Check(WorldPathfinder.NearestGoal(5,5,1,1,[(1,5,1)],(_,_,_,_)=>true) is null,"outside map excluded");
        Check(WorldPathfinder.NearestGoal(5,5,1,1,[(1,3,1)],(fx,fy,x,y)=>!(fx==1&&fy==1&&x==2&&y==1)) is {Steps:4},"directional collision edge respected");
        Check(WorldPathfinder.NextDirection(5,5,1,1,3,1,(_,_)=>true)==3,"existing single-goal API still routes east");
        Check(WorldPathfinder.NextDirection(5,5,1,1,1,1,(_,_)=>true)==null,"single-goal API still stops at destination");
        Check(WorldPathfinder.NearestGoal(5,5,1,1,[(1,3,1)],(_,_,x,y)=>!(x==2&&y==1)) is {Steps:4},"occupied or portal tile cannot shorten route");
        return checks;
    }
}

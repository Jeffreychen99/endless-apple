using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    private static string GroundResourceKey(RechargedWorldState w,WorldGroundItem i)
        =>Key(new {w.CurrentMapId,w.SceneRevision,i.Id,i.ItemId,i.Amount,i.X,i.Y});

    private bool GroundResourceClear(RechargedWorldState w,int x,int y,int radius)
        =>!RetreatThreats(w).Any(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=radius);

    private object GroundResourceCheck(PlaytestCommand c,RechargedWorldState w,WorldMap map)
    {
        var radius=c.ThreatRadius is >=8 and <=20?c.ThreatRadius.Value:8;
        var candidates=new List<object>();var exploration=new List<object>();
        if(w.Player is {} p && w.Entered && !w.TransitionPending)
        {
            var threats=RetreatThreats(w).ToArray();
            bool Clear(int x,int y)=>!threats.Any(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=radius);
            bool Step(int fx,int fy,int x,int y)=>!w.IsOccupied(x,y)&&!IsHuntPortal(map,x,y)
                &&Clear(x,y)&&CanTravelStep(w,map,fx,fy,x,y,planDoorOpening:true);
            var reachable=WorldPathfinder.DistanceField(map.Width,map.Height,p.X,p.Y,Step,
                maxSteps:map.Width*map.Height,maxTiles:map.Width*map.Height);
            bool Reach(int x,int y)=>map.CanWalk(x,y)&&!IsHuntPortal(map,x,y)&&Clear(x,y)&&reachable.ContainsKey((x,y));
            foreach(var item in w.GroundItems.Where(i=>i.ItemId==c.Target).OrderBy(i=>Math.Abs(i.X-p.X)+Math.Abs(i.Y-p.Y)))
            {
                var sides=new[]{(item.X,item.Y),(item.X-1,item.Y),(item.X+1,item.Y),(item.X,item.Y-1),(item.X,item.Y+1)}
                    .OrderBy(q=>Math.Abs(q.Item1-p.X)+Math.Abs(q.Item2-p.Y));
                foreach(var (x,y) in sides)
                {
                    if(!Reach(x,y))continue;
                    candidates.Add(new {item.Id,item.ItemId,item.Amount,item.X,item.Y,key=GroundResourceKey(w,item),approachX=x,approachY=y});break;
                }
            }
            var points=PlaytestGroundSearch.Points(map.Width,map.Height)
                .Where(q=>!(c.ExcludeTargets??[]).Contains(q.Id) && Math.Abs(q.X-p.X)+Math.Abs(q.Y-p.Y)>3)
                .OrderBy(q=>Math.Abs(q.X-p.X)+Math.Abs(q.Y-p.Y));
            foreach(var (id,x,y) in points)
                if(Reach(x,y)){exploration.Add(new {id,x,y});if(exploration.Count>=4)break;}
        }
        return new {state=State(w),candidates,exploration,threatRadius=radius};
    }
}

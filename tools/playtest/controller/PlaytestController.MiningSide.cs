using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    private void RefreshMiningSide(RechargedWorldState world,WorldMap map,long now)
    {
        if(now-activity.Mining.SideCheckedAt<500 || activity.Command is not {Target:{} id,X:{} oldX,Y:{} oldY} c
            || map.ResourceById(id) is not {} node || world.Player is not {} p
            || Math.Abs(p.X-node.X)+Math.Abs(p.Y-node.Y)>8)return;
        activity.Mining.SideCheckedAt=now;
        var guards=world.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).Select(n=>(n.X,n.Y)).ToArray();
        if(guards.Length==0)return;
        PlaytestMiningSide? Side(int x,int y)
        {
            if(!map.CanWalk(x,y) || IsHuntPortal(map,x,y) || world.IsOccupied(x,y) && (p.X,p.Y)!=(x,y))return null;
            var route=WorldPathfinder.RouteWithCost(map.Width,map.Height,p.X,p.Y,x,y,
                (fx,fy,tx,ty)=>!world.IsOccupied(tx,ty) && CanTravelStep(world,map,fx,fy,tx,ty,planDoorOpening:true)
                    && !IsHuntPortal(map,tx,ty) && PlaytestMiningThreats.ClearOfMelee(tx,ty,guards),
                (tx,ty)=>activity.Mining.Route.Cost(tx,ty));
            var steps=(p.X,p.Y)==(x,y)?0:route?.Path.Steps;
            if(steps is null)return null;
            return new(x,y,PlaytestMiningThreats.AttackSteps(map,world.Doors,x,y,guards)??33,
                guards.Min(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y)),steps.Value);
        }
        var current=Side(oldX,oldY);
        var choices=Enumerable.Range(0,4).Select(d=>Side(node.X+(d==1?1:d==3?-1:0),node.Y+(d==2?1:d==0?-1:0)))
            .Where(s=>s is {} candidate && candidate.Reach>=PlaytestMiningThreats.MinimumStartSteps
                && (current is null || candidate.Improves(current.Value)))
            .Select(s=>s!.Value).OrderByDescending(s=>s.Reach).ThenByDescending(s=>s.Clearance).ThenBy(s=>s.Steps).ToArray();
        if(choices.Length==0)return;
        var best=choices[0];
        if((best.X,best.Y)==(oldX,oldY))return;
        activity.RetargetMining(c with {X=best.X,Y=best.Y,Direction=node.Y>best.Y?0:node.X<best.X?1:node.Y<best.Y?2:3});
        output(JsonSerializer.Serialize(new {status="mining-side-updated",node=id,oldX,oldY,x=best.X,y=best.Y,
            oldReach=current?.Reach,reach=best.Reach,oldClearance=current?.Clearance,clearance=best.Clearance,
            oldSteps=current?.Steps,steps=best.Steps}));
    }
}
